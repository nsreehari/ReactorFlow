using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Community.ReactorFlow;

/// <summary>
/// A declarative WinUI graph surface — the WinUI counterpart of the web's React Flow. Renders
/// data-only <see cref="ReactorFlowNode"/>s through a type -> renderer registry and connects them
/// with edges it draws itself as native vector geometry (bezier / step / smooth-step / straight),
/// the same way React Flow owns its edge paths — there is no external connector dependency. Pan,
/// zoom, drag and connect are expressed as pointer handlers over a composition transform
/// (<c>scale</c> + <c>translation</c>), so there is no imperative scroll or layout code. All visual
/// chrome (background, mini-map, controls, panels) is opt-in composition supplied through
/// <see cref="ReactorFlowProps.Background"/> and <see cref="ReactorFlowProps.Overlays"/>; omit it
/// and it simply is not there.
/// </summary>
public sealed class ReactorFlow : Component<ReactorFlowProps>
{
    internal sealed record FlowBox(ReactorFlowNode Node, double X, double Y);

    private sealed record PendingConnection(double Sx, double Sy, ReactorFlowPosition SourceSide, double Cx, double Cy);

    private sealed record ConnectStart(string NodeId, string PortId, ReactorFlowPosition Side, double Sx, double Sy, double ScreenX, double ScreenY);

    private sealed record MarqueeRect(double X0, double Y0, double X1, double Y1);

    internal sealed record AlignGuide(bool Vertical, double Pos, double Start, double End);

    private sealed record ReconnectStart(
        string EdgeId,
        bool MovingSource,
        string FixedNodeId,
        string? FixedPortId,
        double FixedX,
        double FixedY,
        ReactorFlowPosition FixedSide,
        double MovingX,
        double MovingY,
        double ScreenX,
        double ScreenY);

    /// <inheritdoc/>
    public override Element Render()
    {
        ReactorFlowOptions options = Props.Options ?? new ReactorFlowOptions();
        bool systemDark = UseIsDarkTheme();
        bool isDark = options.ColorMode switch
        {
            ReactorFlowColorMode.Light => false,
            ReactorFlowColorMode.Dark => true,
            _ => systemDark,
        };
        ReactorFlowTheme theme = ReactorFlowTheme.Resolve(isDark);

        (ReactorFlowViewport internalViewport, Action<ReactorFlowViewport> setInternalViewport) =
            UseState(Props.Viewport ?? new ReactorFlowViewport());
        (IReadOnlyDictionary<string, (double X, double Y)> localPositions, Action<IReadOnlyDictionary<string, (double X, double Y)>> setLocalPositions) =
            UseState<IReadOnlyDictionary<string, (double X, double Y)>>(
                new Dictionary<string, (double X, double Y)>());
        (IReadOnlySet<string> selectedNodeIds, Action<IReadOnlySet<string>> setSelectedNodeIds) =
            UseState<IReadOnlySet<string>>(new HashSet<string>());
        (string? selectedEdgeId, Action<string?> setSelectedEdgeId) = UseState<string?>(null);
        (string? dragNodeId, Action<string?> setDragNodeId) = UseState<string?>(null);
        (Size paneSize, Action<Size> setPaneSize) = UseState(new Size(0, 0));
        (PendingConnection? pending, Action<PendingConnection?> setPending) = UseState<PendingConnection?>(null);
        (MarqueeRect? marquee, Action<MarqueeRect?> setMarquee) = UseState<MarqueeRect?>(null);
        (IReadOnlyList<AlignGuide> guides, Action<IReadOnlyList<AlignGuide>> setGuides) =
            UseState<IReadOnlyList<AlignGuide>>(Array.Empty<AlignGuide>());

        // Built-in interactivity lock (React Flow's Controls "interactive" toggle). When locked, every
        // user gesture is frozen — nodes can't be dragged/selected, edges can't be selected/reconnected,
        // and the pane can't be panned or scroll-zoomed — while the Controls' own zoom/fit commands
        // still work. Consumers get this for free via ReactorFlow.Controls (ShowInteractive); no
        // external state wiring is required.
        (bool interactive, Action<bool> setInteractive) = UseState(true);
        if (!interactive)
        {
            options = options with
            {
                NodesDraggable = false,
                NodesSelectable = false,
                EdgesSelectable = false,
                EdgesReconnectable = false,
                ElementsDeletable = false,
                PanOnDrag = false,
                ZoomOnScroll = false,
                SelectionOnDrag = false,
            };
        }

        var panningRef = UseRef(false);
        var panStartPointerRef = UseRef(new Point(0, 0));
        var panStartViewportRef = UseRef(new ReactorFlowViewport());
        var dragNodeIdRef = UseRef<string?>(null);
        var dragStartPointerRef = UseRef(new Point(0, 0));
        var dragStartNodeRef = UseRef(new Point(0, 0));
        var dragStartPositionsRef = UseRef<IReadOnlyDictionary<string, (double X, double Y)>?>(null);
        var connectingRef = UseRef<ConnectStart?>(null);
        var reconnectingRef = UseRef<ReconnectStart?>(null);
        var paneRef = this.UseElementRef<Grid>();
        var fitDoneRef = UseRef(false);
        var marqueeingRef = UseRef(false);
        var marqueeStartRef = UseRef(new Point(0, 0));

        ReactorFlowViewport viewport = Props.Viewport ?? internalViewport;
        float zoom = (float)viewport.Zoom;

        void CommitViewport(ReactorFlowViewport next)
        {
            if (Props.Viewport is null)
            {
                setInternalViewport(next);
            }

            Props.OnViewportChange?.Invoke(next);
        }

        // Single choke point for selection so every change also flows out through OnSelectionChange.
        void SelectNodes(IReadOnlySet<string> next)
        {
            setSelectedNodeIds(next);
            Props.OnSelectionChange?.Invoke(next.ToList());
        }

        (double X, double Y) EffectivePos(ReactorFlowNode node) =>
            localPositions.TryGetValue(node.Id, out (double X, double Y) p) ? p : (node.X, node.Y);

        var nodeById = new Dictionary<string, ReactorFlowNode>(Props.Nodes.Count);
        foreach (ReactorFlowNode node in Props.Nodes)
        {
            nodeById[node.Id] = node;
        }

        // Absolute (world) position resolves a node's relative offset against its parent chain,
        // so a child of a sub-flow moves with its parent (React Flow's parent/extent model).
        (double X, double Y) AbsolutePos(ReactorFlowNode node)
        {
            (double rx, double ry) = EffectivePos(node);
            var guard = 0;
            ReactorFlowNode current = node;
            while (current.ParentId is string pid && nodeById.TryGetValue(pid, out ReactorFlowNode? parent) && guard++ < 64)
            {
                (double px, double py) = EffectivePos(parent);
                rx += px;
                ry += py;
                current = parent;
            }

            return (rx, ry);
        }

        var boxes = new Dictionary<string, FlowBox>();
        var effectiveNodes = new List<ReactorFlowNode>(Props.Nodes.Count);
        foreach (ReactorFlowNode node in Props.Nodes)
        {
            (double x, double y) = AbsolutePos(node);
            boxes[node.Id] = new FlowBox(node, x, y);
            effectiveNodes.Add(node with { X = x, Y = y });
        }

        void DoZoom(double factor)
        {
            double cx = paneSize.Width / 2;
            double cy = paneSize.Height / 2;
            CommitViewport(ZoomAround(viewport, factor, cx, cy, options.MinZoom, options.MaxZoom));
        }

        void DoFitView()
        {
            CommitViewport(FitCore(boxes.Values, paneSize, 40, options.MinZoom, options.MaxZoom));
        }

        void DoFocusNode(string nodeId)
        {
            if (paneSize.Width <= 0 || paneSize.Height <= 0)
            {
                return;
            }

            if (!boxes.TryGetValue(nodeId, out FlowBox? box))
            {
                return;
            }

            CommitViewport(FitView(new[] { box.Node with { X = box.X, Y = box.Y } }, paneSize, 40, options.MinZoom, options.MaxZoom));
        }

        UseEffect(
            () =>
            {
                if (options.FitViewOnInit && !fitDoneRef.Current
                    && paneSize.Width > 0 && paneSize.Height > 0 && Props.Nodes.Count > 0)
                {
                    fitDoneRef.Current = true;
                    DoFitView();
                }

                return () => { };
            },
            options.FitViewOnInit,
            paneSize.Width,
            paneSize.Height);

        void DeleteSelection()
        {
            if (!options.ElementsDeletable)
            {
                return;
            }

            if (selectedNodeIds.Count > 0)
            {
                var nodeRemovals = selectedNodeIds
                    .Select(id => (ReactorFlowNodeChange)new ReactorFlowNodeRemoveChange(id))
                    .ToArray();
                Props.OnNodesChange?.Invoke(nodeRemovals);

                var edgeIds = new HashSet<string>();
                foreach (string id in selectedNodeIds)
                {
                    foreach (ReactorFlowEdge e in GetConnectedEdges(id, Props.Edges))
                    {
                        edgeIds.Add(e.Id);
                    }
                }

                if (edgeIds.Count > 0)
                {
                    Props.OnEdgesChange?.Invoke(edgeIds.Select(id => (ReactorFlowEdgeChange)new ReactorFlowEdgeRemoveChange(id)).ToArray());
                }

                setSelectedNodeIds(new HashSet<string>());
                Props.OnSelectionChange?.Invoke(Array.Empty<string>());
                IReadOnlyDictionary<string, (double X, double Y)> trimmed = localPositions;
                foreach (string id in selectedNodeIds)
                {
                    trimmed = Without(trimmed, id);
                }

                setLocalPositions(trimmed);
            }
            else if (selectedEdgeId is string eid)
            {
                Props.OnEdgesChange?.Invoke(new ReactorFlowEdgeChange[] { new ReactorFlowEdgeRemoveChange(eid) });
                setSelectedEdgeId(null);
            }
        }

        var ctxValue = new ReactorFlowContextValue(
            isDark,
            viewport,
            paneSize,
            effectiveNodes,
            theme,
            CommitViewport,
            DoFocusNode,
            () => DoZoom(options.ZoomStep),
            () => DoZoom(1 / options.ZoomStep),
            DoFitView,
            changes => Props.OnNodesChange?.Invoke(changes),
            interactive,
            setInteractive,
            options.MinZoom,
            options.MaxZoom);

        Func<ReactorFlowNodeContext, Element> defaultRenderer = DefaultNodeRenderer(options, theme);

        Func<ReactorFlowNodeContext, Element> ResolveRenderer(string type)
        {
            if (Props.NodeTypes is not null && Props.NodeTypes.TryGetValue(type, out Func<ReactorFlowNodeContext, Element>? r))
            {
                return r;
            }

            return defaultRenderer;
        }

        // ── World layer children: edges, nodes, pending connection ──
        var worldChildren = new List<Element>();

        Rect? visibleWorld = null;
        if (options.OnlyRenderVisibleElements && paneSize.Width > 0 && paneSize.Height > 0 && viewport.Zoom > 0)
        {
            double m = options.VirtualizationMargin;
            double left = (-viewport.X - m) / viewport.Zoom;
            double top = (-viewport.Y - m) / viewport.Zoom;
            double right = (paneSize.Width - viewport.X + m) / viewport.Zoom;
            double bottom = (paneSize.Height - viewport.Y + m) / viewport.Zoom;
            visibleWorld = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        }

        bool IsVisible(double x, double y, double w, double h) =>
            visibleWorld is not Rect vr || RectsIntersect(vr, new Rect(x, y, Math.Max(0, w), Math.Max(0, h)));

        Element BuildReconnectHandle(
            ReactorFlowEdge edge,
            bool movingSource,
            double sx,
            double sy,
            ReactorFlowPosition sSide,
            double tx,
            double ty,
            ReactorFlowPosition tSide)
        {
            double hx = movingSource ? sx : tx;
            double hy = movingSource ? sy : ty;
            const double r = 10;
            return Ellipse()
                .Width(r)
                .Height(r)
                .Fill(new SolidColorBrush(theme.Surface))
                .WithBorder(new SolidColorBrush(theme.Accent), 2)
                .Canvas(hx - (r / 2), hy - (r / 2))
                .OnPointerPressed((sender, args) =>
                {
                    Point screen = args.GetCurrentPoint(null).Position;
                    double fixedX = movingSource ? tx : sx;
                    double fixedY = movingSource ? ty : sy;
                    ReactorFlowPosition fixedSide = movingSource ? tSide : sSide;
                    string fixedNode = movingSource ? edge.Target : edge.Source;
                    string? fixedPort = movingSource ? edge.TargetPort : edge.SourcePort;
                    reconnectingRef.Current = new ReconnectStart(
                        edge.Id, movingSource, fixedNode, fixedPort, fixedX, fixedY, fixedSide, hx, hy, screen.X, screen.Y);
                    setPending(new PendingConnection(fixedX, fixedY, fixedSide, hx, hy));
                    Props.OnConnectStart?.Invoke(fixedNode, fixedPort);
                    args.Handled = true;
                })
                .WithKey($"rf-reconnect-{edge.Id}-{(movingSource ? "s" : "t")}");
        }

        foreach (ReactorFlowEdge edge in Props.Edges)
        {
            if (edge.Hidden || !boxes.TryGetValue(edge.Source, out FlowBox? sourceBox) || !boxes.TryGetValue(edge.Target, out FlowBox? targetBox))
            {
                continue;
            }

            (double sx, double sy, ReactorFlowPosition sSide) = AnchorPoint(sourceBox, edge.SourcePort, isSource: true);
            (double tx, double ty, ReactorFlowPosition tSide) = AnchorPoint(targetBox, edge.TargetPort, isSource: false);

            if (!IsVisible(Math.Min(sx, tx), Math.Min(sy, ty), Math.Abs(tx - sx), Math.Abs(ty - sy)))
            {
                continue;
            }

            Color color = edge.Color ?? Color.FromArgb(255, theme.Subtle.R, theme.Subtle.G, theme.Subtle.B);

            bool edgeSelected = selectedEdgeId == edge.Id;
            bool edgeInteractive = (options.EdgesSelectable && edge.Selectable) || Props.OnEdgeClick is not null;
            Action? onEdgePressed = edgeInteractive
                ? () =>
                {
                    if (options.EdgesSelectable && edge.Selectable)
                    {
                        setSelectedEdgeId(edge.Id);
                        SelectNodes(new HashSet<string>());
                    }

                    paneRef.Current?.Focus(FocusState.Programmatic);
                    Props.OnEdgeClick?.Invoke(edge.Id);
                }
                : null;

            Action? onEdgeDoubleClick = Props.OnEdgeDoubleClick is not null ? () => Props.OnEdgeDoubleClick(edge.Id) : null;

            if (Props.EdgeTypes is not null && Props.EdgeTypes.TryGetValue(edge.Type, out Func<ReactorFlowEdgeContext, Element>? edgeRenderer))
            {
                var ectx = new ReactorFlowEdgeContext(edge, sx, sy, sSide, tx, ty, tSide, edgeSelected, theme);
                var custom = new List<Element>();
                if (onEdgePressed is not null || onEdgeDoubleClick is not null)
                {
                    ReactorFlowEdgeGeometry.Built hit = ReactorFlowEdgeGeometry.Build(
                        edge.Kind, new Point(sx, sy), sSide, new Point(tx, ty), tSide, edge.CornerRadius);
                    Element hitPath = (Path2D() with { Data = hit.Geometry })
                        .Stroke(new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)))
                        .StrokeThickness(Math.Max(12, edge.StrokeWidth + 12))
                        .StrokeLineJoin(PenLineJoin.Round);
                    if (onEdgePressed is not null)
                    {
                        hitPath = hitPath.OnPointerPressed((_, a) =>
                        {
                            onEdgePressed();
                            a.Handled = true;
                        });
                    }

                    if (onEdgeDoubleClick is not null)
                    {
                        hitPath = hitPath.OnDoubleTapped((_, a) =>
                        {
                            onEdgeDoubleClick();
                            a.Handled = true;
                        });
                    }

                    custom.Add(hitPath);
                }

                custom.Add(edgeRenderer(ectx));
                worldChildren.Add(Canvas(custom.ToArray()).WithKey($"rf-edge-{edge.Id}"));
            }
            else
            {
                worldChildren.Add(Component<ReactorFlowEdgeView, ReactorFlowEdgeViewProps>(new ReactorFlowEdgeViewProps(
                    Sx: sx,
                    Sy: sy,
                    SourceSide: sSide,
                    Tx: tx,
                    Ty: ty,
                    TargetSide: tSide,
                    Kind: edge.Kind,
                    CornerRadius: edge.CornerRadius,
                    Color: color,
                    Width: edge.StrokeWidth,
                    Animated: edge.Animated,
                    Label: options.ShowEdgeLabels ? edge.Label : null,
                    Text: theme.Text,
                    Surface: theme.Surface,
                    SurfaceStroke: theme.SurfaceStroke,
                    MarkerStart: edge.MarkerStart,
                    MarkerEnd: edge.MarkerEnd,
                    Selected: edgeSelected,
                    SelectedColor: theme.Accent,
                    OnPressed: onEdgePressed,
                    OnDoubleTapped: onEdgeDoubleClick))
                    .WithKey($"rf-edge-{edge.Id}"));
            }

            if (Props.OnReconnect is not null && options.EdgesReconnectable && edgeSelected)
            {
                worldChildren.Add(BuildReconnectHandle(edge, movingSource: true, sx, sy, sSide, tx, ty, tSide));
                worldChildren.Add(BuildReconnectHandle(edge, movingSource: false, sx, sy, sSide, tx, ty, tSide));
            }
        }

        Element BuildPortHandle(FlowBox box, ReactorFlowPort port)
        {
            (double lx, double ly) = PortLocalPoint(box.Node, port);
            bool canConnect = port.Connectable && Props.OnConnect is not null;
            string key = $"rf-port-{box.Node.Id}-{port.Id}";

            void StartConnect(object sender, PointerRoutedEventArgs args)
            {
                Point screen = args.GetCurrentPoint(null).Position;
                double wx = box.X + lx;
                double wy = box.Y + ly;
                connectingRef.Current = new ConnectStart(box.Node.Id, port.Id, port.Position, wx, wy, screen.X, screen.Y);
                setPending(new PendingConnection(wx, wy, port.Position, wx, wy));
                Props.OnConnectStart?.Invoke(box.Node.Id, port.Id);
                args.Handled = true;
            }

            Func<ReactorFlowPortContext, Element>? portRenderer = null;
            Props.PortTypes?.TryGetValue(port.Type, out portRenderer);

            if (portRenderer is not null)
            {
                var portCtx = new ReactorFlowPortContext(box.Node, port, port.Position, lx, ly, canConnect);
                Element content = portRenderer(portCtx)
                    .HAlign(HorizontalAlignment.Center)
                    .VAlign(VerticalAlignment.Center);
                if (canConnect)
                {
                    content = content.OnPointerPressed(StartConnect);
                }

                // Host a node-sized transparent cell centered on the anchor so arbitrary-size custom
                // content is centered on the port point without measuring it: the edge endpoint and
                // the chip center coincide by construction. The host has no background, so it stays
                // hit-transparent and never blocks the node body.
                return Grid(new[] { GridSize.Star() }, new[] { GridSize.Star() }, content)
                    .Width(box.Node.Width)
                    .Height(box.Node.Height)
                    .Canvas(lx - (box.Node.Width / 2), ly - (box.Node.Height / 2))
                    .WithKey(key);
            }

            double s = options.PortHandleSize;
            Element dot = Ellipse()
                .Width(s)
                .Height(s)
                .Fill(new SolidColorBrush(theme.Accent))
                .WithBorder(new SolidColorBrush(theme.Surface), 2)
                .Canvas(lx - (s / 2), ly - (s / 2));

            if (!canConnect)
            {
                return dot.WithKey(key);
            }

            return dot
                .OnPointerPressed(StartConnect)
                .WithKey(key);
        }

        Element BuildNode(FlowBox box)
        {
            ReactorFlowNode node = box.Node;
            if (node.Hidden || !IsVisible(box.X, box.Y, node.Width, node.Height))
            {
                return Canvas().WithKey($"rf-node-{node.Id}");
            }

            bool selected = selectedNodeIds.Contains(node.Id);
            bool dragging = dragNodeId == node.Id;
            var ctx = new ReactorFlowNodeContext(node, selected, dragging);

            // Auto-measure: the renderer output is width-clamped but height-free, so it lays out at
            // its intrinsic (content-driven) height. Treat the seeded height as a MINIMUM — when the
            // rendered content is taller, report the natural height back through OnNodesChange so the
            // committed node grows to fit (React Flow's node measurement). Grow-only keeps ports,
            // anchors and hand-sized nodes stable. The +1px guard makes it converge in one pass.
            Element content = ResolveRenderer(node.Type)(ctx).Width(node.Width);
            if (Props.OnNodesChange is not null)
            {
                content = content.OnSizeChanged((_, args) =>
                {
                    if (args.NewSize.Height > node.Height + 1)
                    {
                        Props.OnNodesChange(new ReactorFlowNodeChange[]
                        {
                            new ReactorFlowNodeDimensionsChange(node.Id, node.Width, args.NewSize.Height),
                        });
                    }
                });
            }

            var nodeChildren = new List<Element>
            {
                content,
            };

            if (selected)
            {
                nodeChildren.Add(Rectangle()
                    .Width(node.Width)
                    .Height(node.Height)
                    .Fill(new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)))
                    .WithBorder(new SolidColorBrush(theme.Accent), 2)
                    .CornerRadius(options.NodeCornerRadius));
            }

            if (options.ShowPortHandles && node.Ports is not null)
            {
                foreach (ReactorFlowPort port in node.Ports)
                {
                    if (!port.Hidden)
                    {
                        nodeChildren.Add(BuildPortHandle(box, port));
                    }
                }
            }

            CanvasElement canvas = Canvas(nodeChildren.ToArray())
                .Width(node.Width)
                .Height(node.Height)
                .Canvas(box.X, box.Y)
                // Elevate selected/dragged nodes with Canvas.ZIndex rather than reordering the child
                // list. Reordering a Canvas child re-parents its control (PanelChildCollection.Move is
                // RemoveAt + Insert), which drops any in-flight pointer capture and breaks node drag the
                // instant selection changes on the grab press. ZIndex restacks without re-parenting.
                .Set(c => Microsoft.UI.Xaml.Controls.Canvas.SetZIndex(c, (selected || dragging) ? 1 : 0));

            bool nodeSelectable = options.NodesSelectable && node.Selectable;
            bool nodeDraggable = options.NodesDraggable && node.Draggable;
            if (!nodeSelectable && !nodeDraggable)
            {
                return canvas.WithKey($"rf-node-{node.Id}");
            }

            return canvas
                .OnPointerPressed((sender, args) =>
                {
                    if (nodeSelectable)
                    {
                        bool shift = args.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
                        if (shift)
                        {
                            SelectNodes(Toggle(selectedNodeIds, node.Id));
                        }
                        else if (!selectedNodeIds.Contains(node.Id))
                        {
                            SelectNodes(new HashSet<string> { node.Id });
                        }

                        setSelectedEdgeId(null);
                    }

                    paneRef.Current?.Focus(FocusState.Programmatic);
                    Props.OnNodeClick?.Invoke(node.Id);

                    if (nodeDraggable)
                    {
                        (double rx, double ry) = EffectivePos(node);
                        dragNodeIdRef.Current = node.Id;
                        setDragNodeId(node.Id);
                        dragStartPointerRef.Current = args.GetCurrentPoint(null).Position;
                        dragStartNodeRef.Current = new Point(rx, ry);

                        // Capture the start offset of every node that should move with this drag:
                        // a multi-selection drags as a group, but a child whose parent is also
                        // selected is left out (the parent already carries it).
                        var group = new Dictionary<string, (double X, double Y)>();
                        bool multi = selectedNodeIds.Contains(node.Id) && selectedNodeIds.Count > 1;
                        IEnumerable<string> movers = multi ? selectedNodeIds : new[] { node.Id };
                        foreach (string id in movers)
                        {
                            if (!nodeById.TryGetValue(id, out ReactorFlowNode? gn)
                                || !(options.NodesDraggable && gn.Draggable))
                            {
                                continue;
                            }

                            if (multi && gn.ParentId is string gp && selectedNodeIds.Contains(gp))
                            {
                                continue;
                            }

                            group[id] = EffectivePos(gn);
                        }

                        group[node.Id] = (rx, ry);
                        dragStartPositionsRef.Current = group;
                        Props.OnNodeDragStart?.Invoke(node.Id);
                        (sender as UIElement)?.CapturePointer(args.Pointer);
                    }

                    args.Handled = true;
                })
                .OnPointerMoved((sender, args) =>
                {
                    if (dragNodeIdRef.Current != node.Id)
                    {
                        return;
                    }

                    (double nx, double ny, IReadOnlyList<AlignGuide> g) = DragPosition(node, box, args);
                    setGuides(g);

                    // Snap/align is resolved on the grabbed node; the rest of the group rides the
                    // same delta so the selection moves rigidly.
                    double ex = nx - dragStartNodeRef.Current.X;
                    double ey = ny - dragStartNodeRef.Current.Y;
                    IReadOnlyDictionary<string, (double X, double Y)>? starts = dragStartPositionsRef.Current;
                    var overlay = new Dictionary<string, (double X, double Y)>(localPositions);
                    var changes = new List<ReactorFlowNodeChange>();
                    if (starts is not null)
                    {
                        foreach (KeyValuePair<string, (double X, double Y)> kv in starts)
                        {
                            double px = kv.Value.X + ex;
                            double py = kv.Value.Y + ey;
                            overlay[kv.Key] = (px, py);
                            changes.Add(new ReactorFlowNodePositionChange(kv.Key, px, py, Dragging: true));
                        }
                    }
                    else
                    {
                        overlay[node.Id] = (nx, ny);
                        changes.Add(new ReactorFlowNodePositionChange(node.Id, nx, ny, Dragging: true));
                    }

                    setLocalPositions(overlay);
                    Props.OnNodesChange?.Invoke(changes);
                    args.Handled = true;
                })
                .OnPointerReleased((sender, args) =>
                {
                    if (dragNodeIdRef.Current != node.Id)
                    {
                        return;
                    }

                    (double nx, double ny, _) = DragPosition(node, box, args);
                    double ex = nx - dragStartNodeRef.Current.X;
                    double ey = ny - dragStartNodeRef.Current.Y;
                    IReadOnlyDictionary<string, (double X, double Y)>? starts = dragStartPositionsRef.Current;
                    dragNodeIdRef.Current = null;
                    dragStartPositionsRef.Current = null;
                    setDragNodeId(null);
                    setGuides(Array.Empty<AlignGuide>());
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);

                    var changes = new List<ReactorFlowNodeChange>();
                    IReadOnlyDictionary<string, (double X, double Y)> trimmed = localPositions;
                    if (starts is not null)
                    {
                        foreach (KeyValuePair<string, (double X, double Y)> kv in starts)
                        {
                            changes.Add(new ReactorFlowNodePositionChange(kv.Key, kv.Value.X + ex, kv.Value.Y + ey, Dragging: false));
                            trimmed = Without(trimmed, kv.Key);
                        }
                    }
                    else
                    {
                        changes.Add(new ReactorFlowNodePositionChange(node.Id, nx, ny, Dragging: false));
                        trimmed = Without(trimmed, node.Id);
                    }

                    Props.OnNodesChange?.Invoke(changes);

                    // Controlled data: drop the optimistic overlay so props are the source of truth.
                    setLocalPositions(trimmed);
                    Props.OnNodeDragStop?.Invoke(node.Id);
                    args.Handled = true;
                })
                .OnDoubleTapped((_, args) =>
                {
                    if (Props.OnNodeDoubleClick is not null)
                    {
                        Props.OnNodeDoubleClick(node.Id);
                        args.Handled = true;
                    }
                })
                .OnRightTapped((_, args) =>
                {
                    if (Props.OnNodeContextMenu is not null)
                    {
                        Props.OnNodeContextMenu(node.Id);
                        args.Handled = true;
                    }
                })
                .WithKey($"rf-node-{node.Id}");
        }

        // Resolves the dragged node's next relative position, applying snap-to-grid and
        // alignment-to-neighbors, and returns any guide lines to draw for this frame.
        (double Nx, double Ny, IReadOnlyList<AlignGuide> Guides) DragPosition(ReactorFlowNode node, FlowBox box, PointerRoutedEventArgs args)
        {
            Point now = args.GetCurrentPoint(null).Position;
            Point start = dragStartPointerRef.Current;
            Point origin = dragStartNodeRef.Current;
            double nx = origin.X + ((now.X - start.X) / viewport.Zoom);
            double ny = origin.Y + ((now.Y - start.Y) / viewport.Zoom);

            if (options.SnapToGrid && options.SnapGridSize > 0)
            {
                nx = Snap(nx, options.SnapGridSize);
                ny = Snap(ny, options.SnapGridSize);
            }

            IReadOnlyList<AlignGuide> guideList = Array.Empty<AlignGuide>();
            if (options.ShowAlignmentGuides)
            {
                (double relRenderX, double relRenderY) = EffectivePos(node);
                double poX = box.X - relRenderX;
                double poY = box.Y - relRenderY;
                (nx, ny, guideList) = AlignSnap(node, nx, ny, poX, poY, boxes, options.AlignmentThreshold);
            }

            return (nx, ny, guideList);
        }

        foreach (FlowBox box in OrderedBoxes(boxes.Values, nodeById))
        {
            worldChildren.Add(BuildNode(box));
        }

        foreach (AlignGuide guide in guides)
        {
            var guideBrush = new SolidColorBrush(theme.Accent);
            worldChildren.Add(guide.Vertical
                ? Rectangle().Width(1).Height(Math.Max(1, guide.End - guide.Start)).Fill(guideBrush).Canvas(guide.Pos, guide.Start).WithKey($"rf-guide-v-{guide.Pos:F0}-{guide.Start:F0}")
                : Rectangle().Width(Math.Max(1, guide.End - guide.Start)).Height(1).Fill(guideBrush).Canvas(guide.Start, guide.Pos).WithKey($"rf-guide-h-{guide.Pos:F0}-{guide.Start:F0}"));
        }

        if (pending is not null)
        {
            worldChildren.Add(Component<ReactorFlowEdgeView, ReactorFlowEdgeViewProps>(new ReactorFlowEdgeViewProps(
                Sx: pending.Sx,
                Sy: pending.Sy,
                SourceSide: pending.SourceSide,
                Tx: pending.Cx,
                Ty: pending.Cy,
                TargetSide: ReactorFlowPosition.Left,
                Kind: ReactorFlowEdgeKind.Default,
                CornerRadius: 0,
                Color: theme.Accent,
                Width: 2,
                Animated: true,
                Label: null,
                Text: theme.Text,
                Surface: theme.Surface,
                SurfaceStroke: theme.SurfaceStroke))
                .WithKey("rf-pending-connection"));
        }

        Element world = Canvas(worldChildren.ToArray())
            .Scale(zoom)
            .Translation((float)viewport.X, (float)viewport.Y, 0);

        // ── Layer stack: background (world-tracking) · world · overlays (screen) ──
        var layers = new List<Element>();
        if (Props.Background is not null)
        {
            layers.Add(Props.Background);
        }

        layers.Add(world);

        if (Props.Overlays is not null && Props.Overlays.Count > 0)
        {
            layers.Add(Grid(new[] { GridSize.Star() }, new[] { GridSize.Star() }, Props.Overlays.ToArray()));
        }

        if (marquee is not null)
        {
            double mx = Math.Min(marquee.X0, marquee.X1);
            double my = Math.Min(marquee.Y0, marquee.Y1);
            double mw = Math.Abs(marquee.X1 - marquee.X0);
            double mh = Math.Abs(marquee.Y1 - marquee.Y0);
            layers.Add(Canvas(
                Rectangle()
                    .Width(mw)
                    .Height(mh)
                    .Fill(new SolidColorBrush(Color.FromArgb(40, theme.Accent.R, theme.Accent.G, theme.Accent.B)))
                    .WithBorder(new SolidColorBrush(theme.Accent), 1)
                    .Canvas(mx, my))
                .WithKey("rf-marquee"));
        }

        return Grid(new[] { GridSize.Star() }, new[] { GridSize.Star() }, layers.ToArray())
            .Background(new SolidColorBrush(theme.Canvas))
            .Ref(paneRef)
            .Set(ApplyPaneClip)
            .IsTabStop(true)
            .OnSizeChanged((sender, args) =>
            {
                setPaneSize(args.NewSize);
                if (sender is FrameworkElement element)
                {
                    ApplyPaneClip(element);
                }
            })
            .OnKeyDown((sender, args) =>
            {
                if (args.Key is VirtualKey.Delete or VirtualKey.Back)
                {
                    DeleteSelection();
                    args.Handled = true;
                }
            })
            .OnPointerPressed((sender, args) =>
            {
                // Right-button press is reserved for the pane context menu (fired from OnRightTapped);
                // do not start a pan/marquee with it.
                if (args.GetCurrentPoint(sender as UIElement).Properties.IsRightButtonPressed)
                {
                    return;
                }

                bool shift = args.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
                if (!shift)
                {
                    SelectNodes(new HashSet<string>());
                    setSelectedEdgeId(null);
                    Props.OnPaneClick?.Invoke();
                }

                (sender as UIElement)?.Focus(FocusState.Programmatic);

                if (options.NodesSelectable && (options.SelectionOnDrag || shift))
                {
                    Point sp = args.GetCurrentPoint(sender as UIElement).Position;
                    marqueeingRef.Current = true;
                    marqueeStartRef.Current = sp;
                    setMarquee(new MarqueeRect(sp.X, sp.Y, sp.X, sp.Y));
                    (sender as UIElement)?.CapturePointer(args.Pointer);
                    return;
                }

                if (!options.PanOnDrag)
                {
                    return;
                }

                panningRef.Current = true;
                panStartPointerRef.Current = args.GetCurrentPoint(null).Position;
                panStartViewportRef.Current = viewport;
                (sender as UIElement)?.CapturePointer(args.Pointer);
            })
            .OnPointerMoved((sender, args) =>
            {
                if (reconnectingRef.Current is ReconnectStart rs)
                {
                    Point rnow = args.GetCurrentPoint(null).Position;
                    double rcx = rs.MovingX + ((rnow.X - rs.ScreenX) / viewport.Zoom);
                    double rcy = rs.MovingY + ((rnow.Y - rs.ScreenY) / viewport.Zoom);
                    setPending(new PendingConnection(rs.FixedX, rs.FixedY, rs.FixedSide, rcx, rcy));
                    args.Handled = true;
                    return;
                }

                if (connectingRef.Current is ConnectStart cs)
                {
                    Point now = args.GetCurrentPoint(null).Position;
                    double cx = cs.Sx + ((now.X - cs.ScreenX) / viewport.Zoom);
                    double cy = cs.Sy + ((now.Y - cs.ScreenY) / viewport.Zoom);
                    setPending(new PendingConnection(cs.Sx, cs.Sy, cs.Side, cx, cy));
                    args.Handled = true;
                    return;
                }

                if (marqueeingRef.Current)
                {
                    Point sp = args.GetCurrentPoint(sender as UIElement).Position;
                    Point s0 = marqueeStartRef.Current;
                    setMarquee(new MarqueeRect(s0.X, s0.Y, sp.X, sp.Y));
                    args.Handled = true;
                    return;
                }

                if (!panningRef.Current)
                {
                    return;
                }

                Point cur = args.GetCurrentPoint(null).Position;
                Point p0 = panStartPointerRef.Current;
                ReactorFlowViewport v0 = panStartViewportRef.Current;
                CommitViewport(v0 with { X = v0.X + (cur.X - p0.X), Y = v0.Y + (cur.Y - p0.Y) });
            })
            .OnPointerReleased((sender, args) =>
            {
                if (reconnectingRef.Current is ReconnectStart rs)
                {
                    Point rnow = args.GetCurrentPoint(null).Position;
                    double rcx = rs.MovingX + ((rnow.X - rs.ScreenX) / viewport.Zoom);
                    double rcy = rs.MovingY + ((rnow.Y - rs.ScreenY) / viewport.Zoom);
                    (string NodeId, string PortId)? rhit = NearestPort(boxes.Values, rcx, rcy, rs.FixedNodeId, options.ConnectThreshold);
                    if (rhit is (string rn, string rp))
                    {
                        ReactorFlowConnection rconn = rs.MovingSource
                            ? new ReactorFlowConnection(rn, rp, rs.FixedNodeId, rs.FixedPortId)
                            : new ReactorFlowConnection(rs.FixedNodeId, rs.FixedPortId, rn, rp);
                        if (Props.IsValidConnection is null || Props.IsValidConnection(rconn))
                        {
                            Props.OnReconnect?.Invoke(rs.EdgeId, rconn);
                        }
                    }

                    reconnectingRef.Current = null;
                    setPending(null);
                    Props.OnConnectEnd?.Invoke();
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
                    args.Handled = true;
                    return;
                }

                if (connectingRef.Current is ConnectStart cs)
                {
                    Point now = args.GetCurrentPoint(null).Position;
                    double cx = cs.Sx + ((now.X - cs.ScreenX) / viewport.Zoom);
                    double cy = cs.Sy + ((now.Y - cs.ScreenY) / viewport.Zoom);
                    (string NodeId, string PortId)? hit = NearestPort(boxes.Values, cx, cy, cs.NodeId, options.ConnectThreshold);
                    if (hit is (string tn, string tp))
                    {
                        var conn = new ReactorFlowConnection(cs.NodeId, cs.PortId, tn, tp);
                        if (Props.IsValidConnection is null || Props.IsValidConnection(conn))
                        {
                            Props.OnConnect?.Invoke(conn);
                        }
                    }

                    connectingRef.Current = null;
                    setPending(null);
                    Props.OnConnectEnd?.Invoke();
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
                    args.Handled = true;
                    return;
                }

                if (marqueeingRef.Current)
                {
                    Point sp = args.GetCurrentPoint(sender as UIElement).Position;
                    Point s0 = marqueeStartRef.Current;
                    marqueeingRef.Current = false;
                    setMarquee(null);
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);

                    double wx0 = (Math.Min(s0.X, sp.X) - viewport.X) / viewport.Zoom;
                    double wy0 = (Math.Min(s0.Y, sp.Y) - viewport.Y) / viewport.Zoom;
                    double ww = Math.Abs(sp.X - s0.X) / viewport.Zoom;
                    double wh = Math.Abs(sp.Y - s0.Y) / viewport.Zoom;
                    var selRect = new Rect(wx0, wy0, ww, wh);
                    var sel = new HashSet<string>();
                    foreach (FlowBox b in boxes.Values)
                    {
                        if (b.Node.Hidden || !(options.NodesSelectable && b.Node.Selectable))
                        {
                            continue;
                        }

                        if (RectsIntersect(selRect, new Rect(b.X, b.Y, b.Node.Width, b.Node.Height)))
                        {
                            sel.Add(b.Node.Id);
                        }
                    }

                    SelectNodes(sel);
                    args.Handled = true;
                    return;
                }

                if (panningRef.Current)
                {
                    panningRef.Current = false;
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
                }
            })
            .OnPointerWheelChanged((sender, args) =>
            {
                if (!options.ZoomOnScroll)
                {
                    return;
                }

                Point local = args.GetCurrentPoint(sender as UIElement).Position;
                int delta = args.GetCurrentPoint(sender as UIElement).Properties.MouseWheelDelta;
                double factor = delta > 0 ? options.ZoomStep : 1 / options.ZoomStep;
                CommitViewport(ZoomAround(viewport, factor, local.X, local.Y, options.MinZoom, options.MaxZoom));
                args.Handled = true;
            })
            .OnRightTapped((sender, args) =>
            {
                if (Props.OnPaneContextMenu is not null)
                {
                    Props.OnPaneContextMenu();
                    args.Handled = true;
                }
            })
            .Provide(ReactorFlowContext.Current, ctxValue)
            .Flex(grow: 1);
    }

    // ── Composable children (React Flow parity, all opt-in) ─────────────────

    /// <summary>An opt-in background pattern that pans and zooms with the surface.</summary>
    public static Element Background(
        ReactorFlowBackgroundVariant variant = ReactorFlowBackgroundVariant.Dots,
        double gap = 24,
        double size = 1.2,
        Color? color = null)
        => Component<ReactorFlowBackground, ReactorFlowBackgroundProps>(new ReactorFlowBackgroundProps(variant, gap, size, color));

    /// <summary>An opt-in mini-map overview. Place it in <see cref="ReactorFlowProps.Overlays"/>.</summary>
    public static Element MiniMap(ReactorFlowCorner corner = ReactorFlowCorner.BottomRight, double width = 200, double margin = 16)
        => Component<ReactorFlowMiniMap, ReactorFlowMiniMapOptions>(new ReactorFlowMiniMapOptions(corner, width, margin));

    /// <summary>
    /// The opt-in mini-map overview, configured through <see cref="ReactorFlowMiniMapOptions"/>.
    /// Enable <see cref="ReactorFlowMiniMapOptions.Pannable"/> / <see cref="ReactorFlowMiniMapOptions.Zoomable"/>
    /// for React-Flow-style interaction, opt into <see cref="ReactorFlowMiniMapOptions.NodesDraggable"/>
    /// to drag nodes from the map, or supply <see cref="ReactorFlowMiniMapOptions.NodeColor"/> /
    /// <see cref="ReactorFlowMiniMapOptions.MaskColor"/> to restyle it.
    /// </summary>
    public static Element MiniMap(ReactorFlowMiniMapOptions options)
        => Component<ReactorFlowMiniMap, ReactorFlowMiniMapOptions>(options);

    /// <summary>Opt-in zoom / fit-view / interactivity controls. Place it in
    /// <see cref="ReactorFlowProps.Overlays"/>. <paramref name="showInteractive"/> adds React Flow's
    /// interactivity lock (a padlock button that freezes / unfreezes all pointer interaction) with no
    /// external state wiring. Pass <paramref name="extraButtons"/> (built with
    /// <see cref="ControlButton"/>) to append custom actions below the built-in buttons.</summary>
    public static Element Controls(
        ReactorFlowCorner corner = ReactorFlowCorner.BottomLeft,
        bool showZoom = true,
        bool showFitView = true,
        bool showInteractive = true,
        double margin = 16,
        IReadOnlyList<Element>? extraButtons = null)
        => Component<ReactorFlowControls, ReactorFlowControlsProps>(new ReactorFlowControlsProps(corner, showZoom, showFitView, showInteractive, margin, extraButtons));

    /// <summary>
    /// A themed control button matching the built-in zoom / fit-view buttons, for custom actions
    /// appended to <see cref="Controls"/> via its <c>extraButtons</c> parameter. Supply any icon
    /// Element — e.g. <c>Icon(FontIcon("\uE72E"))</c> for a Fluent glyph or <c>Icon(PathIcon(...))</c>
    /// for a vector icon.
    /// </summary>
    public static Element ControlButton(Element icon, string name, Action onClick)
        => Component<ReactorFlowControlButton, ReactorFlowControlButtonProps>(new ReactorFlowControlButtonProps(icon, name, onClick));

    /// <summary>An opt-in corner-pinned panel hosting arbitrary content (React Flow's <c>Panel</c>).</summary>
    public static Element Panel(ReactorFlowCorner corner, Element content, double margin = 16)
        => Component<ReactorFlowPanel, ReactorFlowPanelProps>(new ReactorFlowPanelProps(corner, content, margin));

    /// <summary>A themed handle dot for custom node content (React Flow's <c>Handle</c>).</summary>
    public static Element Handle(ReactorFlowPosition position, double size = 10, Color? color = null)
        => Component<ReactorFlowHandle, ReactorFlowHandleProps>(new ReactorFlowHandleProps(position, size, color));

    /// <summary>
    /// A floating toolbar pinned above (or below) a node, shown while it is selected — React Flow's
    /// <c>&lt;NodeToolbar&gt;</c>. Compose it inside a <c>Canvas</c>-based custom node renderer alongside
    /// the node body; it positions itself outside the node bounds and does not affect layout.
    /// </summary>
    public static Element NodeToolbar(
        ReactorFlowNodeContext ctx,
        Element content,
        ReactorFlowPosition position = ReactorFlowPosition.Top,
        double offset = 10,
        bool? isVisible = null)
    {
        if (!(isVisible ?? ctx.Selected))
        {
            return Canvas().WithKey("rf-node-toolbar");
        }

        const double barHeight = 40;
        double y = position == ReactorFlowPosition.Bottom ? ctx.Height + offset : -(offset + barHeight);
        return Canvas(content.HAlign(HorizontalAlignment.Center).VAlign(VerticalAlignment.Center))
            .Width(ctx.Width)
            .Height(barHeight)
            .Canvas(0, y)
            .WithKey("rf-node-toolbar");
    }

    /// <summary>
    /// Corner resize handles for a node, shown while it is selected — React Flow's
    /// <c>&lt;NodeResizer&gt;</c>. Compose it inside a <c>Canvas</c>-based custom node renderer;
    /// dragging a handle emits dimension (and, for top/left handles, position) changes through
    /// <see cref="ReactorFlowProps.OnNodesChange"/>, so wire that with
    /// <see cref="ApplyNodeChanges"/> for the resize to take effect.
    /// </summary>
    public static Element NodeResizer(
        ReactorFlowNodeContext ctx,
        double minWidth = 40,
        double minHeight = 30,
        Color? color = null,
        bool visibleWhenSelectedOnly = true)
        => Component<ReactorFlowNodeResizer, ReactorFlowNodeResizerProps>(new ReactorFlowNodeResizerProps(
            ctx.Id, ctx.Width, ctx.Height, ctx.Node.X, ctx.Node.Y, ctx.Selected, minWidth, minHeight, color, visibleWhenSelectedOnly));

    // ── Pure helpers (usable without a live surface) ────────────────────────

    /// <summary>
    /// Computes a viewport that frames all <paramref name="nodes"/> within
    /// <paramref name="paneSize"/> with the given padding — React Flow's <c>fitView</c>.
    /// </summary>
    public static ReactorFlowViewport FitView(
        IReadOnlyList<ReactorFlowNode> nodes,
        Size paneSize,
        double padding = 40,
        double minZoom = 0.1,
        double maxZoom = 2.0)
        => FitCore(nodes.Select(n => new FlowBox(n, n.X, n.Y)), paneSize, padding, minZoom, maxZoom);

    /// <summary>
    /// Applies a batch of node changes to a node list, returning a new list — React Flow's
    /// <c>applyNodeChanges</c>. Handles position, dimensions and removal; selection is surface
    /// state and is intentionally ignored here.
    /// </summary>
    public static IReadOnlyList<ReactorFlowNode> ApplyNodeChanges(
        IReadOnlyList<ReactorFlowNodeChange> changes,
        IReadOnlyList<ReactorFlowNode> nodes)
    {
        var byId = nodes.ToDictionary(n => n.Id);
        foreach (ReactorFlowNodeChange change in changes)
        {
            switch (change)
            {
                case ReactorFlowNodePositionChange p when byId.TryGetValue(p.Id, out ReactorFlowNode? n):
                    byId[p.Id] = n with { X = p.X, Y = p.Y };
                    break;
                case ReactorFlowNodeDimensionsChange d when byId.TryGetValue(d.Id, out ReactorFlowNode? n):
                    byId[d.Id] = n with { Width = d.Width, Height = d.Height };
                    break;
                case ReactorFlowNodeRemoveChange r:
                    byId.Remove(r.Id);
                    break;
            }
        }

        return nodes.Where(n => byId.ContainsKey(n.Id)).Select(n => byId[n.Id]).ToList();
    }

    /// <summary>
    /// Applies a batch of edge changes to an edge list, returning a new list — React Flow's
    /// <c>applyEdgeChanges</c>. Handles removal; selection is surface state.
    /// </summary>
    public static IReadOnlyList<ReactorFlowEdge> ApplyEdgeChanges(
        IReadOnlyList<ReactorFlowEdgeChange> changes,
        IReadOnlyList<ReactorFlowEdge> edges)
    {
        var removed = new HashSet<string>();
        foreach (ReactorFlowEdgeChange change in changes)
        {
            if (change is ReactorFlowEdgeRemoveChange r)
            {
                removed.Add(r.Id);
            }
        }

        return removed.Count == 0 ? edges : edges.Where(e => !removed.Contains(e.Id)).ToList();
    }

    /// <summary>
    /// Returns every edge attached to the node <paramref name="nodeId"/> as source or target —
    /// React Flow's <c>getConnectedEdges</c>. Useful when removing a node to also remove its edges.
    /// </summary>
    public static IReadOnlyList<ReactorFlowEdge> GetConnectedEdges(
        string nodeId,
        IReadOnlyList<ReactorFlowEdge> edges)
        => edges.Where(e => e.Source == nodeId || e.Target == nodeId).ToList();

    /// <summary>
    /// Derives the edge list from node topology: every <see cref="ReactorFlowPort.Links"/> entry on
    /// a node's ports becomes a <see cref="ReactorFlowEdge"/>. Use this when the graph declares its
    /// connections on the ports themselves instead of maintaining a separate edge list. Edge ids are
    /// deterministic — <c>"{nodeId}:{portId}-&gt;{targetId}:{targetPortId}"</c> — and each edge is
    /// wired source-port to target-port so <see cref="ReactorFlow"/> routes and anchors it the same
    /// way as any authored edge. Ports without links (and nodes without ports) contribute nothing.
    /// </summary>
    public static IReadOnlyList<ReactorFlowEdge> DeriveEdges(IReadOnlyList<ReactorFlowNode> nodes)
    {
        var edges = new List<ReactorFlowEdge>();
        foreach (ReactorFlowNode node in nodes)
        {
            if (node.Ports is null)
            {
                continue;
            }

            foreach (ReactorFlowPort port in node.Ports)
            {
                if (port.Links is null)
                {
                    continue;
                }

                foreach (ReactorFlowPortLink link in port.Links)
                {
                    edges.Add(new ReactorFlowEdge(
                        Id: $"{node.Id}:{port.Id}->{link.Target}:{link.TargetPort}",
                        Source: node.Id,
                        Target: link.Target,
                        SourcePort: port.Id,
                        TargetPort: link.TargetPort,
                        Label: link.Label,
                        Animated: link.Animated));
                }
            }
        }

        return edges;
    }

    /// <summary>
    /// Computes the edge path for <paramref name="kind"/> between two anchor points — the dispatcher
    /// behind <see cref="GetBezierPath"/> / <see cref="GetSmoothStepPath"/> / <see cref="GetStepPath"/>
    /// / <see cref="GetStraightPath"/> (React Flow's <c>getBezierPath</c> family). The returned
    /// geometry is freshly allocated, so it may be attached to a single <c>Path</c>.
    /// </summary>
    public static ReactorFlowEdgePath GetEdgePath(
        ReactorFlowEdgeKind kind,
        Point source,
        ReactorFlowPosition sourceSide,
        Point target,
        ReactorFlowPosition targetSide,
        double cornerRadius = 0)
    {
        ReactorFlowEdgeGeometry.Built built = ReactorFlowEdgeGeometry.Build(kind, source, sourceSide, target, targetSide, cornerRadius);
        return new ReactorFlowEdgePath(built.Geometry, built.Mid, built.Tip, built.EndDir);
    }

    /// <summary>Computes a bezier edge path between two anchor points — React Flow's <c>getBezierPath</c>.</summary>
    public static ReactorFlowEdgePath GetBezierPath(Point source, ReactorFlowPosition sourceSide, Point target, ReactorFlowPosition targetSide)
        => GetEdgePath(ReactorFlowEdgeKind.Default, source, sourceSide, target, targetSide);

    /// <summary>
    /// Computes a rounded orthogonal edge path between two anchor points — React Flow's
    /// <c>getSmoothStepPath</c>. <paramref name="cornerRadius"/> is the corner rounding.
    /// </summary>
    public static ReactorFlowEdgePath GetSmoothStepPath(Point source, ReactorFlowPosition sourceSide, Point target, ReactorFlowPosition targetSide, double cornerRadius = 16)
        => GetEdgePath(ReactorFlowEdgeKind.SmoothStep, source, sourceSide, target, targetSide, cornerRadius);

    /// <summary>
    /// Computes a square (non-rounded) orthogonal edge path between two anchor points — React Flow's
    /// <c>getSmoothStepPath</c> with <c>borderRadius: 0</c>.
    /// </summary>
    public static ReactorFlowEdgePath GetStepPath(Point source, ReactorFlowPosition sourceSide, Point target, ReactorFlowPosition targetSide)
        => GetEdgePath(ReactorFlowEdgeKind.Step, source, sourceSide, target, targetSide);

    /// <summary>Computes a straight edge path between two anchor points — React Flow's <c>getStraightPath</c>.</summary>
    public static ReactorFlowEdgePath GetStraightPath(Point source, Point target)
        => GetEdgePath(ReactorFlowEdgeKind.Straight, source, ReactorFlowPosition.Right, target, ReactorFlowPosition.Left);

    /// <summary>
    /// Positions custom label/interactive content at an edge's geometric midpoint (world
    /// coordinates) — the WinUI counterpart of React Flow's <c>&lt;EdgeLabelRenderer&gt;</c>. Compose
    /// it inside a custom edge renderer alongside <see cref="BaseEdge"/>; unlike an SVG label the
    /// <paramref name="content"/> is a live element, so buttons and inputs inside it are interactive.
    /// The midpoint tracks the edge's routing style (bezier / step / smooth-step / straight), not just
    /// the straight-line center.
    /// </summary>
    public static Element EdgeLabelRenderer(ReactorFlowEdgeContext ctx, Element content, double offsetX = 0, double offsetY = 0)
    {
        ReactorFlowEdgeGeometry.Built built = ReactorFlowEdgeGeometry.Build(
            ctx.Edge.Kind,
            new Point(ctx.SourceX, ctx.SourceY),
            ctx.SourceSide,
            new Point(ctx.TargetX, ctx.TargetY),
            ctx.TargetSide,
            ctx.Edge.CornerRadius);
        return content.Canvas(built.Mid.X + offsetX, built.Mid.Y + offsetY);
    }

    /// <summary>
    /// Returns the nodes whose (absolute) bounds intersect <paramref name="node"/>'s bounds — React
    /// Flow's <c>getIntersectingNodes</c>. Positions are flattened through the parent chain, so
    /// sub-flow children compare in world space. When <paramref name="partially"/> is <c>true</c> any
    /// overlap counts; when <c>false</c> a node counts only if it is fully contained within
    /// <paramref name="node"/>. The node itself and hidden nodes are excluded.
    /// </summary>
    public static IReadOnlyList<ReactorFlowNode> GetIntersectingNodes(
        ReactorFlowNode node,
        IReadOnlyList<ReactorFlowNode> nodes,
        bool partially = true)
    {
        Rect area = AbsoluteRect(node, nodes);
        var result = new List<ReactorFlowNode>();
        foreach (ReactorFlowNode other in nodes)
        {
            if (other.Id == node.Id || other.Hidden)
            {
                continue;
            }

            Rect otherRect = AbsoluteRect(other, nodes);
            if (partially ? RectsIntersect(area, otherRect) : RectContains(area, otherRect))
            {
                result.Add(other);
            }
        }

        return result;
    }

    /// <summary>
    /// Tests whether <paramref name="node"/>'s (absolute) bounds intersect the world-space
    /// <paramref name="area"/> — React Flow's <c>isNodeIntersecting</c>. When
    /// <paramref name="partially"/> is <c>true</c> any overlap counts; when <c>false</c> the node must
    /// be fully contained within <paramref name="area"/>.
    /// </summary>
    public static bool IsNodeIntersecting(
        ReactorFlowNode node,
        Rect area,
        IReadOnlyList<ReactorFlowNode> nodes,
        bool partially = true)
    {
        Rect nodeRect = AbsoluteRect(node, nodes);
        return partially ? RectsIntersect(area, nodeRect) : RectContains(area, nodeRect);
    }

    private static Rect AbsoluteRect(ReactorFlowNode node, IReadOnlyList<ReactorFlowNode> nodes)
    {
        (double x, double y) = GetAbsolutePosition(node.Id, nodes);
        return new Rect(x, y, Math.Max(0, node.Width), Math.Max(0, node.Height));
    }

    private static bool RectContains(Rect outer, Rect inner) =>
        outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

    /// <summary>
    /// Converts a screen (pane-relative) point into world/flow coordinates for the given
    /// <paramref name="viewport"/> — React Flow's <c>screenToFlowPosition</c>. Inverse of
    /// <see cref="FlowToScreenPosition"/>.
    /// </summary>
    public static Point ScreenToFlowPosition(Point screenPosition, ReactorFlowViewport viewport)
    {
        double zoom = viewport.Zoom <= 0 ? 1 : viewport.Zoom;
        return new Point((screenPosition.X - viewport.X) / zoom, (screenPosition.Y - viewport.Y) / zoom);
    }

    /// <summary>
    /// Converts a world/flow point into screen (pane-relative) coordinates for the given
    /// <paramref name="viewport"/> — React Flow's <c>flowToScreenPosition</c>. Inverse of
    /// <see cref="ScreenToFlowPosition"/>.
    /// </summary>
    public static Point FlowToScreenPosition(Point flowPosition, ReactorFlowViewport viewport)
        => new((flowPosition.X * viewport.Zoom) + viewport.X, (flowPosition.Y * viewport.Zoom) + viewport.Y);

    /// <summary>
    /// Returns a new edge list with <paramref name="edgeId"/>'s endpoints replaced by
    /// <paramref name="connection"/> — React Flow's <c>reconnectEdge</c>. Pair this with
    /// <see cref="ReactorFlowProps.OnReconnect"/> to apply a dragged edge reconnection.
    /// </summary>
    public static IReadOnlyList<ReactorFlowEdge> ReconnectEdge(
        string edgeId,
        ReactorFlowConnection connection,
        IReadOnlyList<ReactorFlowEdge> edges)
        => edges.Select(e => e.Id == edgeId
            ? e with
            {
                Source = connection.Source,
                SourcePort = connection.SourcePort,
                Target = connection.Target,
                TargetPort = connection.TargetPort,
            }
            : e).ToList();

    /// <summary>
    /// Renders the standard edge path (bezier / step / smooth-step / straight) plus markers for a
    /// custom edge registered in <see cref="ReactorFlowProps.EdgeTypes"/> — React Flow's
    /// <c>&lt;BaseEdge&gt;</c>. Compose it inside a custom edge renderer and add your own label or
    /// button positioned at <see cref="ReactorFlowEdgeContext.Center"/>.
    /// </summary>
    public static Element BaseEdge(
        ReactorFlowEdgeContext ctx,
        Color? color = null,
        double? width = null,
        bool? animated = null,
        ReactorFlowEdgeMarker markerStart = ReactorFlowEdgeMarker.None,
        ReactorFlowEdgeMarker markerEnd = ReactorFlowEdgeMarker.Arrow)
    {
        Color resolved = color
            ?? ctx.Edge.Color
            ?? Color.FromArgb(255, ctx.Theme.Subtle.R, ctx.Theme.Subtle.G, ctx.Theme.Subtle.B);
        return Component<ReactorFlowEdgeView, ReactorFlowEdgeViewProps>(new ReactorFlowEdgeViewProps(
            Sx: ctx.SourceX,
            Sy: ctx.SourceY,
            SourceSide: ctx.SourceSide,
            Tx: ctx.TargetX,
            Ty: ctx.TargetY,
            TargetSide: ctx.TargetSide,
            Kind: ctx.Edge.Kind,
            CornerRadius: ctx.Edge.CornerRadius,
            Color: resolved,
            Width: width ?? ctx.Edge.StrokeWidth,
            Animated: animated ?? ctx.Edge.Animated,
            Label: null,
            Text: ctx.Theme.Text,
            Surface: ctx.Theme.Surface,
            SurfaceStroke: ctx.Theme.SurfaceStroke,
            MarkerStart: markerStart,
            MarkerEnd: markerEnd,
            Selected: ctx.Selected,
            SelectedColor: ctx.Theme.Accent));
    }

    // ── Internals ───────────────────────────────────────────────────────────

    private static Func<ReactorFlowNodeContext, Element> DefaultNodeRenderer(ReactorFlowOptions options, ReactorFlowTheme theme)
        => ctx =>
        {
            string label = ctx.Data?.ToString() ?? ctx.Id;
            return Border(
                TextBlock(label)
                    .Foreground(new SolidColorBrush(theme.Text))
                    .Margin(12, 8))
                .Background(new SolidColorBrush(theme.Surface))
                .WithBorder(new SolidColorBrush(theme.SurfaceStroke), 1)
                .CornerRadius(options.NodeCornerRadius);
        };

    internal static (double X, double Y) PortLocalPoint(ReactorFlowNode node, ReactorFlowPort port) => port.Position switch
    {
        ReactorFlowPosition.Top => (node.Width * port.Alignment, 0),
        ReactorFlowPosition.Bottom => (node.Width * port.Alignment, node.Height),
        ReactorFlowPosition.Left => (0, node.Height * port.Alignment),
        _ => (node.Width, node.Height * port.Alignment),
    };

    private static (double X, double Y, ReactorFlowPosition Side) AnchorPoint(FlowBox box, string? portId, bool isSource)
    {
        ReactorFlowNode node = box.Node;
        if (portId is not null && node.Ports is not null)
        {
            foreach (ReactorFlowPort port in node.Ports)
            {
                if (port.Id == portId)
                {
                    (double lx, double ly) = PortLocalPoint(node, port);
                    return (box.X + lx, box.Y + ly, port.Position);
                }
            }
        }

        // Default handles: source exits right-center, target enters left-center.
        return isSource
            ? (box.X + node.Width, box.Y + (node.Height / 2), ReactorFlowPosition.Right)
            : (box.X, box.Y + (node.Height / 2), ReactorFlowPosition.Left);
    }

    private static (string NodeId, string PortId)? NearestPort(
        IEnumerable<FlowBox> boxes,
        double wx,
        double wy,
        string excludeNodeId,
        double threshold)
    {
        (string, string)? best = null;
        double bestDist = threshold * threshold;
        foreach (FlowBox box in boxes)
        {
            if (box.Node.Id == excludeNodeId || box.Node.Ports is null)
            {
                continue;
            }

            foreach (ReactorFlowPort port in box.Node.Ports)
            {
                if (port.Hidden || !port.Connectable)
                {
                    continue;
                }

                (double lx, double ly) = PortLocalPoint(box.Node, port);
                double dx = (box.X + lx) - wx;
                double dy = (box.Y + ly) - wy;
                double d = (dx * dx) + (dy * dy);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = (box.Node.Id, port.Id);
                }
            }
        }

        return best;
    }

    internal static ReactorFlowViewport ZoomAround(
        ReactorFlowViewport viewport,
        double factor,
        double px,
        double py,
        double minZoom,
        double maxZoom)
    {
        double target = Math.Clamp(viewport.Zoom * factor, minZoom, maxZoom);
        double applied = target / viewport.Zoom;
        // Keep the pane point (px,py) fixed: worldPoint = (p - vp)/zoom stays put.
        double nx = px - ((px - viewport.X) * applied);
        double ny = py - ((py - viewport.Y) * applied);
        return new ReactorFlowViewport(nx, ny, target);
    }

    private static ReactorFlowViewport FitCore(
        IEnumerable<FlowBox> boxes,
        Size paneSize,
        double padding,
        double minZoom,
        double maxZoom)
    {
        var list = boxes.Where(b => !b.Node.Hidden).ToList();
        if (list.Count == 0 || paneSize.Width <= 0 || paneSize.Height <= 0)
        {
            return new ReactorFlowViewport();
        }

        double minX = list.Min(b => b.X);
        double minY = list.Min(b => b.Y);
        double maxX = list.Max(b => b.X + b.Node.Width);
        double maxY = list.Max(b => b.Y + b.Node.Height);
        double contentW = Math.Max(1, maxX - minX);
        double contentH = Math.Max(1, maxY - minY);

        double zoom = Math.Clamp(
            Math.Min((paneSize.Width - (2 * padding)) / contentW, (paneSize.Height - (2 * padding)) / contentH),
            minZoom,
            maxZoom);

        double x = ((paneSize.Width - (contentW * zoom)) / 2) - (minX * zoom);
        double y = ((paneSize.Height - (contentH * zoom)) / 2) - (minY * zoom);
        return new ReactorFlowViewport(x, y, zoom);
    }

    private static IEnumerable<FlowBox> OrderedBoxes(
        IEnumerable<FlowBox> boxes,
        IReadOnlyDictionary<string, ReactorFlowNode> nodeById)
    {
        int Depth(ReactorFlowNode n)
        {
            int d = 0;
            var guard = 0;
            ReactorFlowNode cur = n;
            while (cur.ParentId is string pid && nodeById.TryGetValue(pid, out ReactorFlowNode? p) && guard++ < 64)
            {
                d++;
                cur = p;
            }

            return d;
        }

        // Parents render before their children. Selected/dragged elevation is applied with
        // Canvas.ZIndex in BuildNode, NOT by reordering the child list: reordering a Canvas child
        // re-parents its control (RemoveAt + Insert) and would drop an in-flight pointer capture,
        // breaking node drag the instant selection changes on the grab press. Keeping the list order
        // stable across renders avoids that re-parent.
        return boxes.OrderBy(b => Depth(b.Node));
    }

    private static IReadOnlySet<string> Toggle(IReadOnlySet<string> set, string id)
    {
        var copy = new HashSet<string>(set);
        if (!copy.Add(id))
        {
            copy.Remove(id);
        }

        return copy;
    }

    private static bool RectsIntersect(Rect a, Rect b) =>
        a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    // WinUI panels do not clip children to their bounds by default. ReactorFlow's translated/scaled
    // world Canvas can otherwise paint outside the viewport and over screen-space overlays like the
    // minimap, making the minimap viewport appear inconsistent with what the user sees. Keep a clip
    // rectangle synced to the pane's actual size so only the true viewport is visible.
    private static void ApplyPaneClip(FrameworkElement element)
    {
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            return;
        }

        element.Clip = new RectangleGeometry
        {
            Rect = new Rect(0, 0, element.ActualWidth, element.ActualHeight),
        };
    }

    internal static (double Nx, double Ny, IReadOnlyList<AlignGuide> Guides) AlignSnap(
        ReactorFlowNode node,
        double relX,
        double relY,
        double parentOffX,
        double parentOffY,
        IReadOnlyDictionary<string, FlowBox> boxes,
        double threshold)
    {
        double left = parentOffX + relX;
        double top = parentOffY + relY;
        double w = node.Width;
        double h = node.Height;

        double bestXDist = threshold;
        double snapLeft = left;
        AlignGuide? vGuide = null;
        double bestYDist = threshold;
        double snapTop = top;
        AlignGuide? hGuide = null;

        (double Line, double ToLeft)[] candX = { (left, 0), (left + (w / 2), -w / 2), (left + w, -w) };
        (double Line, double ToTop)[] candY = { (top, 0), (top + (h / 2), -h / 2), (top + h, -h) };

        foreach (FlowBox b in boxes.Values)
        {
            if (b.Node.Id == node.Id || b.Node.Hidden)
            {
                continue;
            }

            double oLeft = b.X, oTop = b.Y, oW = b.Node.Width, oH = b.Node.Height;
            double[] otherX = { oLeft, oLeft + (oW / 2), oLeft + oW };
            double[] otherY = { oTop, oTop + (oH / 2), oTop + oH };

            foreach ((double Line, double ToLeft) c in candX)
            {
                foreach (double o in otherX)
                {
                    double d = Math.Abs(c.Line - o);
                    if (d < bestXDist)
                    {
                        bestXDist = d;
                        snapLeft = o + c.ToLeft;
                        vGuide = new AlignGuide(true, o, Math.Min(top, oTop), Math.Max(top + h, oTop + oH));
                    }
                }
            }

            foreach ((double Line, double ToTop) c in candY)
            {
                foreach (double o in otherY)
                {
                    double d = Math.Abs(c.Line - o);
                    if (d < bestYDist)
                    {
                        bestYDist = d;
                        snapTop = o + c.ToTop;
                        hGuide = new AlignGuide(false, o, Math.Min(left, oLeft), Math.Max(left + w, oLeft + oW));
                    }
                }
            }
        }

        var guides = new List<AlignGuide>(2);
        if (vGuide is not null)
        {
            guides.Add(vGuide);
        }

        if (hGuide is not null)
        {
            guides.Add(hGuide);
        }

        return (snapLeft - parentOffX, snapTop - parentOffY, guides);
    }

    /// <summary>
    /// Snaps a coordinate to the nearest multiple of <paramref name="grid"/> (React Flow's
    /// <c>snapToGrid</c>). A non-positive grid returns the value unchanged.
    /// </summary>
    public static double Snap(double value, double grid) => grid <= 0 ? value : Math.Round(value / grid) * grid;

    /// <summary>
    /// Returns the nodes whose bounds intersect the viewport (expanded by <paramref name="margin"/>) —
    /// the culling behind <see cref="ReactorFlowOptions.OnlyRenderVisibleElements"/>. Node positions
    /// are treated as absolute; use <see cref="GetAbsolutePosition"/> to flatten a sub-flow first.
    /// </summary>
    public static IReadOnlyList<ReactorFlowNode> GetVisibleNodes(
        IReadOnlyList<ReactorFlowNode> nodes,
        ReactorFlowViewport viewport,
        Size paneSize,
        double margin = 0)
    {
        if (paneSize.Width <= 0 || paneSize.Height <= 0 || viewport.Zoom <= 0)
        {
            return nodes;
        }

        double left = (-viewport.X - margin) / viewport.Zoom;
        double top = (-viewport.Y - margin) / viewport.Zoom;
        double right = (paneSize.Width - viewport.X + margin) / viewport.Zoom;
        double bottom = (paneSize.Height - viewport.Y + margin) / viewport.Zoom;
        var vr = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        return nodes.Where(n => !n.Hidden && RectsIntersect(vr, new Rect(n.X, n.Y, n.Width, n.Height))).ToList();
    }

    /// <summary>
    /// Resolves a node's absolute (world) position by summing its relative offset with its
    /// parent chain — the flattening behind sub-flows (React Flow's parent/child model).
    /// </summary>
    public static (double X, double Y) GetAbsolutePosition(string nodeId, IReadOnlyList<ReactorFlowNode> nodes)
    {
        var byId = nodes.ToDictionary(n => n.Id);
        if (!byId.TryGetValue(nodeId, out ReactorFlowNode? node))
        {
            return (0, 0);
        }

        double x = node.X, y = node.Y;
        var guard = 0;
        ReactorFlowNode cur = node;
        while (cur.ParentId is string pid && byId.TryGetValue(pid, out ReactorFlowNode? p) && guard++ < 64)
        {
            x += p.X;
            y += p.Y;
            cur = p;
        }

        return (x, y);
    }

    private static IReadOnlyDictionary<string, (double X, double Y)> Without(
        IReadOnlyDictionary<string, (double X, double Y)> source,
        string key)
    {
        if (!source.ContainsKey(key))
        {
            return source;
        }

        var copy = new Dictionary<string, (double X, double Y)>(source);
        copy.Remove(key);
        return copy;
    }
}
