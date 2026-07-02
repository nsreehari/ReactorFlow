using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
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
    private sealed record FlowBox(ReactorFlowNode Node, double X, double Y);

    private sealed record PendingConnection(double Sx, double Sy, ReactorFlowPosition SourceSide, double Cx, double Cy);

    private sealed record ConnectStart(string NodeId, string PortId, ReactorFlowPosition Side, double Sx, double Sy, double ScreenX, double ScreenY);

    /// <inheritdoc/>
    public override Element Render()
    {
        ReactorFlowOptions options = Props.Options ?? new ReactorFlowOptions();
        bool isDark = UseIsDarkTheme();
        ReactorFlowTheme theme = ReactorFlowTheme.Resolve(isDark);

        (ReactorFlowViewport internalViewport, Action<ReactorFlowViewport> setInternalViewport) =
            UseState(Props.Viewport ?? new ReactorFlowViewport());
        (IReadOnlyDictionary<string, (double X, double Y)> localPositions, Action<IReadOnlyDictionary<string, (double X, double Y)>> setLocalPositions) =
            UseState<IReadOnlyDictionary<string, (double X, double Y)>>(
                new Dictionary<string, (double X, double Y)>());
        (string? selectedNodeId, Action<string?> setSelectedNodeId) = UseState<string?>(null);
        (string? selectedEdgeId, Action<string?> setSelectedEdgeId) = UseState<string?>(null);
        (string? dragNodeId, Action<string?> setDragNodeId) = UseState<string?>(null);
        (Size paneSize, Action<Size> setPaneSize) = UseState(new Size(0, 0));
        (PendingConnection? pending, Action<PendingConnection?> setPending) = UseState<PendingConnection?>(null);

        var panningRef = UseRef(false);
        var panStartPointerRef = UseRef(new Point(0, 0));
        var panStartViewportRef = UseRef(new ReactorFlowViewport());
        var dragNodeIdRef = UseRef<string?>(null);
        var dragStartPointerRef = UseRef(new Point(0, 0));
        var dragStartNodeRef = UseRef(new Point(0, 0));
        var connectingRef = UseRef<ConnectStart?>(null);
        var paneRef = UseRef<UIElement?>(null);
        var fitDoneRef = UseRef(false);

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

        (double X, double Y) EffectivePos(ReactorFlowNode node) =>
            localPositions.TryGetValue(node.Id, out (double X, double Y) p) ? p : (node.X, node.Y);

        var boxes = new Dictionary<string, FlowBox>();
        var effectiveNodes = new List<ReactorFlowNode>(Props.Nodes.Count);
        foreach (ReactorFlowNode node in Props.Nodes)
        {
            (double x, double y) = EffectivePos(node);
            boxes[node.Id] = new FlowBox(node, x, y);
            effectiveNodes.Add(localPositions.ContainsKey(node.Id) ? node with { X = x, Y = y } : node);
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

            if (selectedNodeId is string nid)
            {
                Props.OnNodesChange?.Invoke(new ReactorFlowNodeChange[] { new ReactorFlowNodeRemoveChange(nid) });
                ReactorFlowEdgeChange[] connected = GetConnectedEdges(nid, Props.Edges)
                    .Select(e => (ReactorFlowEdgeChange)new ReactorFlowEdgeRemoveChange(e.Id))
                    .ToArray();
                if (connected.Length > 0)
                {
                    Props.OnEdgesChange?.Invoke(connected);
                }

                setSelectedNodeId(null);
                setLocalPositions(Without(localPositions, nid));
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
            () => DoZoom(options.ZoomStep),
            () => DoZoom(1 / options.ZoomStep),
            DoFitView);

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

        foreach (ReactorFlowEdge edge in Props.Edges)
        {
            if (edge.Hidden || !boxes.TryGetValue(edge.Source, out FlowBox? sourceBox) || !boxes.TryGetValue(edge.Target, out FlowBox? targetBox))
            {
                continue;
            }

            (double sx, double sy, ReactorFlowPosition sSide) = AnchorPoint(sourceBox, edge.SourcePort, isSource: true);
            (double tx, double ty, ReactorFlowPosition tSide) = AnchorPoint(targetBox, edge.TargetPort, isSource: false);
            Color color = edge.Color ?? Color.FromArgb(255, theme.Subtle.R, theme.Subtle.G, theme.Subtle.B);

            bool edgeSelected = selectedEdgeId == edge.Id;
            bool edgeInteractive = (options.EdgesSelectable && edge.Selectable) || Props.OnEdgeClick is not null;
            Action? onEdgePressed = edgeInteractive
                ? () =>
                {
                    if (options.EdgesSelectable && edge.Selectable)
                    {
                        setSelectedEdgeId(edge.Id);
                        setSelectedNodeId(null);
                    }

                    paneRef.Current?.Focus(FocusState.Programmatic);
                    Props.OnEdgeClick?.Invoke(edge.Id);
                }
                : null;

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
                Arrow: true,
                Label: options.ShowEdgeLabels ? edge.Label : null,
                Text: theme.Text,
                Surface: theme.Surface,
                SurfaceStroke: theme.SurfaceStroke,
                Selected: edgeSelected,
                SelectedColor: theme.Accent,
                OnPressed: onEdgePressed))
                .WithKey($"rf-edge-{edge.Id}"));
        }

        Element BuildPortHandle(FlowBox box, ReactorFlowPort port)
        {
            (double lx, double ly) = PortLocalPoint(box.Node, port);
            double s = options.PortHandleSize;
            Element dot = Ellipse()
                .Width(s)
                .Height(s)
                .Fill(new SolidColorBrush(theme.Accent))
                .WithBorder(new SolidColorBrush(theme.Surface), 2)
                .Canvas(lx - (s / 2), ly - (s / 2));

            bool canConnect = port.Connectable && Props.OnConnect is not null;
            if (!canConnect)
            {
                return dot.WithKey($"rf-port-{box.Node.Id}-{port.Id}");
            }

            return dot
                .OnPointerPressed((sender, args) =>
                {
                    Point screen = args.GetCurrentPoint(null).Position;
                    double wx = box.X + lx;
                    double wy = box.Y + ly;
                    connectingRef.Current = new ConnectStart(box.Node.Id, port.Id, port.Position, wx, wy, screen.X, screen.Y);
                    setPending(new PendingConnection(wx, wy, port.Position, wx, wy));
                    args.Handled = true;
                })
                .WithKey($"rf-port-{box.Node.Id}-{port.Id}");
        }

        Element BuildNode(FlowBox box)
        {
            ReactorFlowNode node = box.Node;
            if (node.Hidden)
            {
                return Canvas().WithKey($"rf-node-{node.Id}");
            }

            bool selected = selectedNodeId == node.Id;
            bool dragging = dragNodeId == node.Id;
            var ctx = new ReactorFlowNodeContext(node, selected, dragging);

            var nodeChildren = new List<Element>
            {
                ResolveRenderer(node.Type)(ctx).Width(node.Width).Height(node.Height),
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
                .Canvas(box.X, box.Y);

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
                        setSelectedNodeId(node.Id);
                        setSelectedEdgeId(null);
                    }

                    paneRef.Current?.Focus(FocusState.Programmatic);
                    Props.OnNodeClick?.Invoke(node.Id);

                    if (nodeDraggable)
                    {
                        dragNodeIdRef.Current = node.Id;
                        setDragNodeId(node.Id);
                        dragStartPointerRef.Current = args.GetCurrentPoint(null).Position;
                        dragStartNodeRef.Current = new Point(box.X, box.Y);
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

                    Point now = args.GetCurrentPoint(null).Position;
                    Point start = dragStartPointerRef.Current;
                    Point origin = dragStartNodeRef.Current;
                    double nx = origin.X + ((now.X - start.X) / viewport.Zoom);
                    double ny = origin.Y + ((now.Y - start.Y) / viewport.Zoom);
                    setLocalPositions(With(localPositions, node.Id, (nx, ny)));
                    Props.OnNodesChange?.Invoke(new ReactorFlowNodeChange[]
                    {
                        new ReactorFlowNodePositionChange(node.Id, nx, ny, Dragging: true),
                    });
                    args.Handled = true;
                })
                .OnPointerReleased((sender, args) =>
                {
                    if (dragNodeIdRef.Current != node.Id)
                    {
                        return;
                    }

                    Point now = args.GetCurrentPoint(null).Position;
                    Point start = dragStartPointerRef.Current;
                    Point origin = dragStartNodeRef.Current;
                    double nx = origin.X + ((now.X - start.X) / viewport.Zoom);
                    double ny = origin.Y + ((now.Y - start.Y) / viewport.Zoom);
                    dragNodeIdRef.Current = null;
                    setDragNodeId(null);
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
                    Props.OnNodesChange?.Invoke(new ReactorFlowNodeChange[]
                    {
                        new ReactorFlowNodePositionChange(node.Id, nx, ny, Dragging: false),
                    });

                    // Controlled data: drop the optimistic overlay so props are the source of truth.
                    setLocalPositions(Without(localPositions, node.Id));
                    args.Handled = true;
                })
                .WithKey($"rf-node-{node.Id}");
        }

        foreach (FlowBox box in OrderedBoxes(boxes.Values, selectedNodeId))
        {
            worldChildren.Add(BuildNode(box));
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
                Arrow: false,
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

        return Grid(new[] { GridSize.Star() }, new[] { GridSize.Star() }, layers.ToArray())
            .Background(new SolidColorBrush(theme.Canvas))
            .Set(g => paneRef.Current = g)
            .IsTabStop(true)
            .OnSizeChanged((sender, args) => setPaneSize(args.NewSize))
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
                setSelectedNodeId(null);
                setSelectedEdgeId(null);
                (sender as UIElement)?.Focus(FocusState.Programmatic);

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
                if (connectingRef.Current is ConnectStart cs)
                {
                    Point now = args.GetCurrentPoint(null).Position;
                    double cx = cs.Sx + ((now.X - cs.ScreenX) / viewport.Zoom);
                    double cy = cs.Sy + ((now.Y - cs.ScreenY) / viewport.Zoom);
                    setPending(new PendingConnection(cs.Sx, cs.Sy, cs.Side, cx, cy));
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
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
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
        => Component<ReactorFlowMiniMap, ReactorFlowMiniMapProps>(new ReactorFlowMiniMapProps(corner, width, margin));

    /// <summary>Opt-in zoom / fit-view controls. Place it in <see cref="ReactorFlowProps.Overlays"/>.</summary>
    public static Element Controls(
        ReactorFlowCorner corner = ReactorFlowCorner.BottomLeft,
        bool showZoom = true,
        bool showFitView = true,
        double margin = 16)
        => Component<ReactorFlowControls, ReactorFlowControlsProps>(new ReactorFlowControlsProps(corner, showZoom, showFitView, margin));

    /// <summary>An opt-in corner-pinned panel hosting arbitrary content (React Flow's <c>Panel</c>).</summary>
    public static Element Panel(ReactorFlowCorner corner, Element content, double margin = 16)
        => Component<ReactorFlowPanel, ReactorFlowPanelProps>(new ReactorFlowPanelProps(corner, content, margin));

    /// <summary>A themed handle dot for custom node content (React Flow's <c>Handle</c>).</summary>
    public static Element Handle(ReactorFlowPosition position, double size = 10, Color? color = null)
        => Component<ReactorFlowHandle, ReactorFlowHandleProps>(new ReactorFlowHandleProps(position, size, color));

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

    private static (double X, double Y) PortLocalPoint(ReactorFlowNode node, ReactorFlowPort port) => port.Position switch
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

    private static ReactorFlowViewport ZoomAround(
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

    private static IEnumerable<FlowBox> OrderedBoxes(IEnumerable<FlowBox> boxes, string? selectedId)
    {
        // Render the selected node last so it sits above its peers.
        return boxes.OrderBy(b => b.Node.Id == selectedId ? 1 : 0);
    }

    private static IReadOnlyDictionary<string, (double X, double Y)> With(
        IReadOnlyDictionary<string, (double X, double Y)> source,
        string key,
        (double X, double Y) value)
    {
        var copy = new Dictionary<string, (double X, double Y)>(source) { [key] = value };
        return copy;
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
