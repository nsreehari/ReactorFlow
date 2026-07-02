// Reactor.Community.ReactorFlow — sample app.
// A generic, self-contained graph editor: draggable nodes with input/output ports on all
// four sides, a stateful interactive node, themed edges (bezier / smooth-step / step / animated),
// pan / zoom, drag-to-connect, and the opt-in Background / MiniMap / Controls / Panel chrome.
// Nothing here is tied to any particular domain — it is the WinUI equivalent of a React Flow
// "getting started" board.

using Microsoft.UI;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Media;
using Reactor.Community.ReactorFlow;
using Windows.UI;
using static Microsoft.UI.Reactor.Factories;

ReactorApp.Run<SampleApp>("Reactor.Community.ReactorFlow", width: 1040, height: 720);

// Shell: a single getting-started board. The whole surface — nodes, edges, chrome, and the
// UsePersistedFlowLayout persistence — lives in EditorBoard, which owns node geometry through the
// layout hook. Every prop/param is exposed on the board's right-hand panel.
internal sealed class SampleApp : Component
{
    public override Element Render() => Component<EditorBoard>();
}

internal sealed class EditorBoard : Component
{
    internal static readonly Color Indigo = Color.FromArgb(255, 92, 107, 192);
    internal static readonly Color Teal = Color.FromArgb(255, 0, 150, 136);
    internal static readonly Color Rose = Color.FromArgb(255, 216, 76, 112);

    public override Element Render() => RenderEachTime(ctx => Render(ctx));

    private static Element Render(RenderContext ctx)
    {
        (IReadOnlyList<ReactorFlowEdge> edges, Action<IReadOnlyList<ReactorFlowEdge>> setEdges) = ctx.UseState(SeedEdges());
        (string status, Action<string> setStatus) = ctx.UseState("ready");

        // Live-editable props surfaced on the right panel (corner combos use index 0 = Off,
        // 1..4 = the four corners). Change any of these and the ReactorFlow surface re-renders.
        (int miniMapIndex, Action<int> setMiniMapIndex) = ctx.UseState(4);   // Bottom-right
        (int controlsIndex, Action<int> setControlsIndex) = ctx.UseState(3); // Bottom-left
        (int panelIndex, Action<int> setPanelIndex) = ctx.UseState(1);       // Top-left
        (int backgroundIndex, Action<int> setBackgroundIndex) = ctx.UseState(0); // Dots
        (int colorMode, Action<int> setColorMode) = ctx.UseState(0);         // System
        (bool snapToGrid, Action<bool> setSnapToGrid) = ctx.UseState(false);
        (bool alignGuides, Action<bool> setAlignGuides) = ctx.UseState(true);
        (bool panOnDrag, Action<bool> setPanOnDrag) = ctx.UseState(true);
        (bool zoomOnScroll, Action<bool> setZoomOnScroll) = ctx.UseState(true);
        (bool portHandles, Action<bool> setPortHandles) = ctx.UseState(true);
        (bool edgeLabels, Action<bool> setEdgeLabels) = ctx.UseState(true);
        (bool fitViewInit, Action<bool> setFitViewInit) = ctx.UseState(false);
        (bool nodesDraggable, Action<bool> setNodesDraggable) = ctx.UseState(true);
        (bool onlyVisible, Action<bool> setOnlyVisible) = ctx.UseState(true);
        (bool miniPannable, Action<bool> setMiniPannable) = ctx.UseState(true);
        (bool miniZoomable, Action<bool> setMiniZoomable) = ctx.UseState(true);
        (bool miniNodesDraggable, Action<bool> setMiniNodesDraggable) = ctx.UseState(true);

        // Node geometry (positions/sizes + viewport) is owned by the UsePersistedFlowLayout hook and
        // committed to an in-memory blob — the persistence board folded into the editor. "Reset layout"
        // clears the blob so the nodes re-seed to their starting arrangement.
        (string? persisted, Action<string?> setPersisted) = ctx.UseState<string?>(null);
        IReadOnlyList<ReactorFlowNode> baseNodes = ctx.UseMemo(SeedNodes, "seed");
        PersistedFlowLayout layout = ctx.UsePersistedFlowLayout(persisted, baseNodes, blob => setPersisted(blob));

        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["input"] = ctx => NodeCard(ctx, Indigo),
            ["counter"] = ctx => Component<CounterNode, CounterNodeProps>(new CounterNodeProps(ctx)),
            ["stats"] = ctx => NodeCard(ctx, Teal),
            ["output"] = ctx => NodeCard(ctx, Rose),
            ["group"] = ctx => GroupCard(ctx),
            ["resizable"] = ctx => ResizableCard(ctx),
            ["notes"] = ctx => NotesCard(ctx),
        };

        // A custom edge type: the standard path (BaseEdge) plus a delete button placed with
        // EdgeLabelRenderer, which anchors interactive content at the edge's routing-aware midpoint.
        var edgeTypes = new Dictionary<string, Func<ReactorFlowEdgeContext, Element>>
        {
            ["button"] = ctx => Canvas(
                ReactorFlow.BaseEdge(ctx),
                ReactorFlow.EdgeLabelRenderer(
                    ctx,
                    Border(
                        Button("\u2715", () => setEdges(edges.Where(e => e.Id != ctx.Id).ToList()))
                            .AutomationName("Delete edge"))
                        .Background(new SolidColorBrush(Color.FromArgb(230, 40, 40, 48)))
                        .CornerRadius(10),
                    offsetX: -14,
                    offsetY: -14)),
        };

        // A custom port type: ReactorFlow centers this chip on the port's anchor point, so the chip
        // and the edge endpoint always coincide, and a pointer press still starts a drag-to-connect.
        var portTypes = new Dictionary<string, Func<ReactorFlowPortContext, Element>>
        {
            ["labeled"] = ctx => Border(
                    TextBlock(ctx.Data?.ToString() ?? ctx.Id)
                        .FontSize(10)
                        .Foreground(new SolidColorBrush(Colors.White))
                        .Margin(8, 2))
                .Background(new SolidColorBrush(ctx.Connectable ? Indigo : Color.FromArgb(255, 120, 130, 150)))
                .WithBorder(new SolidColorBrush(Color.FromArgb(230, 18, 20, 28)), 1)
                .CornerRadius(9),
        };

        var options = new ReactorFlowOptions(
            PanOnDrag: panOnDrag,
            ZoomOnScroll: zoomOnScroll,
            ShowPortHandles: portHandles,
            ShowEdgeLabels: edgeLabels,
            NodesDraggable: nodesDraggable,
            FitViewOnInit: fitViewInit,
            SnapToGrid: snapToGrid,
            ShowAlignmentGuides: alignGuides,
            OnlyRenderVisibleElements: onlyVisible,
            ColorMode: ColorModeFor(colorMode));

        Element? background = backgroundIndex switch
        {
            0 => ReactorFlow.Background(ReactorFlowBackgroundVariant.Dots, gap: 26),
            1 => ReactorFlow.Background(ReactorFlowBackgroundVariant.Lines, gap: 26),
            _ => null,
        };

        var overlays = new List<Element>();
        if (miniMapIndex != 0)
        {
            overlays.Add(ReactorFlow.MiniMap(new ReactorFlowMiniMapOptions(
                CornerFor(miniMapIndex),
                Pannable: miniPannable,
                Zoomable: miniZoomable,
                NodesDraggable: miniNodesDraggable,
                NodeColor: MiniMapTint,
                NodeScale: n => n.Type == "group" ? 1.0 : 1.35)));
        }

        if (controlsIndex != 0)
        {
            // The interactivity lock (padlock) is a built-in Controls button (ShowInteractive), so no
            // custom wiring is needed here. ReactorFlow.ControlButton + extraButtons remain available
            // for app-specific actions.
            overlays.Add(ReactorFlow.Controls(CornerFor(controlsIndex)));
        }

        if (panelIndex != 0)
        {
            overlays.Add(ReactorFlow.Panel(CornerFor(panelIndex), HeaderPanel(status)));
        }

        Element flow = Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: layout.Nodes,
            Edges: edges,
            NodeTypes: nodeTypes,
            EdgeTypes: edgeTypes,
            PortTypes: portTypes,
            Viewport: layout.Viewport,
            OnNodesChange: layout.OnNodesChange,
            OnViewportChange: layout.OnViewportChange,
            OnEdgesChange: changes => setEdges(ReactorFlow.ApplyEdgeChanges(changes, edges)),
            OnConnect: connection => setEdges(AddEdge(edges, connection)),
            OnReconnect: (edgeId, connection) => setEdges(ReactorFlow.ReconnectEdge(edgeId, connection, edges)),
            IsValidConnection: connection => connection.Source != connection.Target,
            OnNodeDoubleClick: id => setStatus($"double-clicked {id}"),
            OnNodeContextMenu: id => setStatus($"context menu on {id}"),
            OnEdgeDoubleClick: id => setStatus($"double-clicked edge {id}"),
            OnPaneClick: () => setStatus("pane clicked"),
            OnPaneContextMenu: () => setStatus("pane context menu"),
            OnSelectionChange: ids => setStatus(ids.Count == 0 ? "selection cleared" : $"selected: {string.Join(", ", ids)}"),
            OnConnectStart: (nodeId, portId) => setStatus($"connecting from {nodeId}:{portId}"),
            OnConnectEnd: () => setStatus("connect ended"),
            Options: options,
            Background: background,
            Overlays: overlays));

        string[] corners = { "Off", "Top-left", "Top-right", "Bottom-left", "Bottom-right" };
        Element rightPanel = Border(
            ScrollView(
                VStack(10,
                    VStack(2,
                        TextBlock("Reactor.Community.ReactorFlow")
                            .FontSize(15)
                            .Bold()
                            .Foreground(new SolidColorBrush(Color.FromArgb(255, 22, 32, 48))),
                        TextBlock("Interactive sample")
                            .FontSize(11)
                            .Foreground(new SolidColorBrush(Color.FromArgb(255, 70, 88, 110)))),
                    TextBlock("Props")
                        .FontSize(13)
                        .Bold()
                        .Foreground(new SolidColorBrush(Color.FromArgb(255, 22, 32, 48))),

                    // Chrome — the opt-in overlays and their placement.
                    GroupHeader("Chrome"),
                    LabeledCombo("MiniMap", corners, miniMapIndex, setMiniMapIndex),
                    LabeledCombo("Controls", corners, controlsIndex, setControlsIndex),
                    LabeledCombo("Panel", corners, panelIndex, setPanelIndex),
                    LabeledCombo("Background", new[] { "Dots", "Lines", "None" }, backgroundIndex, setBackgroundIndex),
                    LabeledCombo("Color mode", new[] { "System", "Light", "Dark" }, colorMode, setColorMode),

                    // Interaction — pan / zoom and node manipulation.
                    GroupHeader("Interaction"),
                    PropCheck("Pan on drag", panOnDrag, setPanOnDrag),
                    PropCheck("Zoom on scroll", zoomOnScroll, setZoomOnScroll),
                    PropCheck("Nodes draggable", nodesDraggable, setNodesDraggable),
                    PropCheck("Snap to grid", snapToGrid, setSnapToGrid),
                    PropCheck("Align guides", alignGuides, setAlignGuides),

                    // Rendering — what the flow surface draws.
                    GroupHeader("Rendering"),
                    PropCheck("Port handles", portHandles, setPortHandles),
                    PropCheck("Edge labels", edgeLabels, setEdgeLabels),
                    PropCheck("Only visible", onlyVisible, setOnlyVisible),
                    PropCheck("Fit view on init", fitViewInit, setFitViewInit),

                    // MiniMap — behaviour of the overview inset.
                    GroupHeader("MiniMap"),
                    PropCheck("MiniMap pannable", miniPannable, setMiniPannable),
                    PropCheck("MiniMap zoomable", miniZoomable, setMiniZoomable),
                    PropCheck("MiniMap node-drag", miniNodesDraggable, setMiniNodesDraggable),
                    TextBlock("Layout persistence")
                        .FontSize(13)
                        .Bold()
                        .Foreground(new SolidColorBrush(Color.FromArgb(255, 22, 32, 48))),
                    TextBlock(string.IsNullOrEmpty(persisted)
                            ? "drag a node to persist layout"
                            : $"{persisted!.Length} B saved — Reset re-seeds")
                        .FontSize(11)
                        .Foreground(new SolidColorBrush(Color.FromArgb(255, 28, 92, 165))),
                    Button("Reset layout", () => setPersisted(null)).AutomationName("Reset layout"))
                    .Margin(14, 12)))
            .Width(232)
            .Background(new SolidColorBrush(Color.FromArgb(255, 214, 231, 249)));

        return Grid(
            new[] { GridSize.Star(), GridSize.Auto },
            new[] { GridSize.Star() },
            flow.Grid(column: 0),
            rightPanel.Grid(column: 1));
    }

    private static ReactorFlowColorMode ColorModeFor(int index) => index switch
    {
        1 => ReactorFlowColorMode.Light,
        2 => ReactorFlowColorMode.Dark,
        _ => ReactorFlowColorMode.System,
    };

    private static ReactorFlowCorner CornerFor(int index) => index switch
    {
        1 => ReactorFlowCorner.TopLeft,
        2 => ReactorFlowCorner.TopRight,
        3 => ReactorFlowCorner.BottomLeft,
        _ => ReactorFlowCorner.BottomRight,
    };

    private static Element LabeledCombo(string label, string[] items, int index, Action<int> onChange)
        => VStack(2,
            TextBlock(label)
                .FontSize(10)
                .Foreground(new SolidColorBrush(Color.FromArgb(255, 60, 78, 100))),
            ComboBox(items, index, onChange).Width(200));

    // Small subheading that separates the right-panel props into logical groups.
    private static Element GroupHeader(string label)
        => TextBlock(label.ToUpperInvariant())
            .FontSize(10)
            .Bold()
            .Foreground(new SolidColorBrush(Color.FromArgb(255, 96, 112, 138)));

    private static Element PropCheck(string label, bool value, Action<bool> onChange)
        => CheckBox((bool?)value, onChange, label)
            .Foreground(new SolidColorBrush(Color.FromArgb(255, 30, 40, 55)));

    // Tints each mini-map node rect by node type so the overview reads like the board itself.
    private static Color MiniMapTint(ReactorFlowNode node) => node.Type switch
    {
        "input" => Indigo,
        "output" => Rose,
        "stats" => Teal,
        _ => Color.FromArgb(255, 120, 130, 150),
    };

    internal static Element NodeCard(ReactorFlowNodeContext ctx, Color accent)
        => Border(
            VStack(4,
                TextBlock(ctx.Data?.ToString() ?? ctx.Id)
                    .FontSize(14)
                    .Foreground(new SolidColorBrush(Colors.White)),
                TextBlock(ctx.Dragging ? "dragging…" : ctx.Selected ? "selected" : "drag me")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(210, 255, 255, 255))))
                .Margin(14, 10))
            .Background(new SolidColorBrush(accent))
            .CornerRadius(12);

    // A tall node whose content is taller than its seeded height — ReactorFlow measures the
    // rendered content and grows the node to fit (content-driven auto-height).
    private static Element NotesCard(ReactorFlowNodeContext ctx)
        => Border(
            VStack(6,
                TextBlock(ctx.Data?.ToString() ?? "Notes")
                    .FontSize(14)
                    .Bold()
                    .Foreground(new SolidColorBrush(Colors.White)),
                TextBlock("This node seeds a small height, but its content is tall.")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255))),
                TextBlock("ReactorFlow measures the rendered content and grows the node")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255))),
                TextBlock("to fit — no manual resize needed.")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255))),
                TextBlock(ctx.Selected ? "selected" : "drag me")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255))))
                .Margin(14, 12))
            .Background(new SolidColorBrush(Color.FromArgb(255, 123, 97, 178)))
            .CornerRadius(12);

    // A sub-flow container: child nodes carry ParentId and move with it.
    private static Element GroupCard(ReactorFlowNodeContext ctx)
        => Border(
            TextBlock(ctx.Data?.ToString() ?? "Group")
                .FontSize(12)
                .Foreground(new SolidColorBrush(Colors.White))
                .Margin(12, 8)
                .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Top))
            .Background(new SolidColorBrush(Color.FromArgb(36, 92, 107, 192)))
            .WithBorder(new SolidColorBrush(Color.FromArgb(170, 92, 107, 192)), 1)
            .CornerRadius(14);

    // A Canvas-based node that composes NodeToolbar + NodeResizer (shown while selected).
    private static Element ResizableCard(ReactorFlowNodeContext ctx)
        => Canvas(
                Border(
                    VStack(4,
                        TextBlock(ctx.Data?.ToString() ?? "Resizable")
                            .FontSize(14)
                            .Foreground(new SolidColorBrush(Colors.White)),
                        TextBlock(ctx.Selected ? "drag a corner to resize" : "click to select")
                            .FontSize(11)
                            .Foreground(new SolidColorBrush(Color.FromArgb(210, 255, 255, 255))))
                        .Margin(14, 10))
                    .Background(new SolidColorBrush(Teal))
                    .CornerRadius(12)
                    .Width(ctx.Width)
                    .Height(ctx.Height),
                ReactorFlow.NodeToolbar(
                    ctx,
                    Border(
                        TextBlock("Resizable node")
                            .FontSize(11)
                            .Foreground(new SolidColorBrush(Colors.White))
                            .Margin(8, 3))
                        .Background(new SolidColorBrush(Color.FromArgb(220, 40, 40, 48)))
                        .CornerRadius(8)),
                ReactorFlow.NodeResizer(ctx, minWidth: 150, minHeight: 80))
            .Width(ctx.Width)
            .Height(ctx.Height);

    private static Element HeaderPanel(string status)
        => Border(
            VStack(2,
                TextBlock("Reactor.Community.ReactorFlow")
                    .FontSize(15)
                    .Foreground(new SolidColorBrush(Colors.White)),
                TextBlock("Drag nodes (guides align) • Shift+drag to marquee-select • scroll to zoom • drag a port to connect • select an edge then drag an endpoint to reconnect • Delete removes selection")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(210, 255, 255, 255))),
                TextBlock($"event: {status}")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(255, 130, 200, 255))))
                .Margin(14, 10))
            .Background(new SolidColorBrush(Color.FromArgb(220, 40, 40, 48)))
            .CornerRadius(10);

    internal static ReactorFlowPort Port(string id, ReactorFlowPosition side)
        => new(id, side);

    private static IReadOnlyList<ReactorFlowNode> SeedNodes() => new List<ReactorFlowNode>
    {
        new("input", 90, 250, 180, 78, Type: "input", Data: "Input source",
            Ports: new[] { new ReactorFlowPort("out", ReactorFlowPosition.Right, Type: "labeled", Data: "source"), Port("aux", ReactorFlowPosition.Bottom) }),
        new("counter", 380, 130, 200, 104, Type: "counter", Data: "Interactive",
            Ports: new[]
            {
                Port("in", ReactorFlowPosition.Left),
                new ReactorFlowPort("out", ReactorFlowPosition.Right, Type: "labeled", Data: "sum"),
                Port("top", ReactorFlowPosition.Top),
            }),
        new("stats", 380, 360, 180, 78, Type: "stats", Data: "Stats panel",
            Ports: new[] { Port("in", ReactorFlowPosition.Left), Port("out", ReactorFlowPosition.Right) }),
        new("output", 690, 250, 180, 78, Type: "output", Data: "Output sink",
            Ports: new[] { Port("in", ReactorFlowPosition.Left), Port("note", ReactorFlowPosition.Top) }),

        // A sub-flow: the group is a node; its children carry ParentId and move with it.
        new("group", 60, 470, 320, 190, Type: "group", Data: "Sub-flow group"),
        new("grouped-a", 24, 44, 150, 60, Type: "stats", Data: "Grouped A", ParentId: "group",
            Ports: new[] { Port("out", ReactorFlowPosition.Right) }),
        new("grouped-b", 146, 110, 150, 60, Type: "output", Data: "Grouped B", ParentId: "group",
            Ports: new[] { Port("in", ReactorFlowPosition.Left) }),

        // A resizable node composing NodeToolbar + NodeResizer.
        new("resizable", 700, 470, 200, 110, Type: "resizable", Data: "Resize me",
            Ports: new[] { Port("in", ReactorFlowPosition.Left) }),

        // A tall node seeded short — ReactorFlow auto-grows it to fit its content height.
        new("notes", 940, 130, 240, 60, Type: "notes", Data: "Auto-height notes",
            Ports: new[] { Port("in", ReactorFlowPosition.Left) }),
    };

    private static IReadOnlyList<ReactorFlowEdge> SeedEdges() => new List<ReactorFlowEdge>
    {
        new("e1", "input", "counter", "out", "in", Label: "flow"),
        new("e2", "input", "stats", "aux", "in", Kind: ReactorFlowEdgeKind.SmoothStep, Label: "aux",
            MarkerEnd: ReactorFlowEdgeMarker.ArrowClosed),
        new("e3", "counter", "output", "out", "in", Animated: true, Label: "count"),
        // A custom "button" edge type — draws BaseEdge plus an inline delete button at its center.
        new("e4", "stats", "output", "out", "note", Kind: ReactorFlowEdgeKind.Step, Type: "button",
            MarkerEnd: ReactorFlowEdgeMarker.Dot),
    };

    private static IReadOnlyList<ReactorFlowEdge> AddEdge(
        IReadOnlyList<ReactorFlowEdge> edges,
        ReactorFlowConnection connection)
    {
        string id = $"e-{connection.Source}:{connection.SourcePort}->{connection.Target}:{connection.TargetPort}";
        if (edges.Any(e => e.Id == id))
        {
            return edges;
        }

        var next = new List<ReactorFlowEdge>(edges)
        {
            new(id, connection.Source, connection.Target, connection.SourcePort, connection.TargetPort, Animated: true),
        };
        return next;
    }
}

// A node renderer is just an Element factory, so a node can be a full Reactor component with
// its own hooks and local state — here an interactive click counter.
internal sealed record CounterNodeProps(ReactorFlowNodeContext Ctx);

internal sealed class CounterNode : Component<CounterNodeProps>
{
    public override Element Render()
    {
        (int count, Action<int> setCount) = UseState(0);
        return Border(
            VStack(8,
                TextBlock(Props.Ctx.Data?.ToString() ?? "Counter")
                    .FontSize(14)
                    .Foreground(new SolidColorBrush(Colors.White)),
                Button($"Clicked {count}\u00d7", () => setCount(count + 1))
                    .AutomationName("Increment counter"))
                .Margin(14, 12))
            .Background(new SolidColorBrush(Color.FromArgb(255, 92, 107, 192)))
            .CornerRadius(12);
    }
}
