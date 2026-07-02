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

// Shell: a two-mode switch. "Editor" is the full getting-started board; "Persistence" is a smaller
// board that demonstrates the two topology/persistence helpers — ReactorFlow.DeriveEdges (edges built
// from each port's Links) and the UsePersistedFlowLayout hook (node positions/sizes + viewport restored
// from, and written back to, a blob held by the shell). Because UsePersistedFlowLayout is a RenderContext
// extension, the persistence board is a function component (Memo(ctx => …)) whose hook-bearing body lives
// in PersistenceScreen.Render. The shell keeps the layout blob so it survives switching boards — drag a
// node, switch to Editor and back, and the arrangement is restored.
internal sealed class SampleApp : Component
{
    public override Element Render()
    {
        (string mode, Action<string> setMode) = UseState("editor");
        (string? persisted, Action<string?> setPersisted) = UseState<string?>(null);

        Element board = mode == "persistence"
            ? Memo(ctx => PersistenceScreen.Render(ctx, persisted, blob => setPersisted(blob)))
            : Component<EditorBoard>();

        return Grid(
            new[] { GridSize.Star() },
            new[] { GridSize.Auto, GridSize.Star() },
            ModeBar(mode, setMode, persisted).Grid(row: 0),
            board.Grid(row: 1));
    }

    private static Element ModeBar(string mode, Action<string> setMode, string? persisted)
        => Border(
            HStack(10,
                TextBlock("ReactorFlow samples")
                    .FontSize(14)
                    .Foreground(new SolidColorBrush(Colors.White))
                    .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Center),
                ModeButton("Editor", "editor", mode, setMode),
                ModeButton("Persistence + DeriveEdges", "persistence", mode, setMode),
                TextBlock(mode == "persistence"
                        ? (string.IsNullOrEmpty(persisted)
                            ? "layout: drag a node to persist"
                            : $"layout: {persisted!.Length} B persisted (survives board switch)")
                        : "the full editor board")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(255, 130, 200, 255)))
                    .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Center))
                .Margin(14, 8))
            .Background(new SolidColorBrush(Color.FromArgb(255, 30, 30, 36)));

    private static Element ModeButton(string label, string value, string mode, Action<string> setMode)
    {
        var button = Button(label, () => setMode(value)).AutomationName(label);
        return mode == value ? button.AccentButton() : button;
    }
}

// The persistence board, as a function component. `Render` is a plain static method so the hook calls
// sit directly in a Render-named body (the analyzer treats Render / Use* methods as valid hook sites);
// SampleApp mounts it through Memo(ctx => PersistenceScreen.Render(ctx, …)).
internal static class PersistenceScreen
{
    // Demonstrates BOTH helpers. UsePersistedFlowLayout owns the controlled node positions/sizes and
    // viewport (restored from `persisted`, committed back through `onCommit`); the base nodes declare
    // their connections on port Links, and DeriveEdges turns that topology into the edge list.
    public static Element Render(RenderContext ctx, string? persisted, Action<string> onCommit)
    {
        IReadOnlyList<ReactorFlowNode> baseNodes = ctx.UseMemo(Seed, "persist-seed");
        PersistedFlowLayout layout = ctx.UsePersistedFlowLayout(persisted, baseNodes, onCommit);
        IReadOnlyList<ReactorFlowEdge> edges = ReactorFlow.DeriveEdges(layout.Nodes);

        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["input"] = c => EditorBoard.NodeCard(c, EditorBoard.Indigo),
            ["step"] = c => EditorBoard.NodeCard(c, EditorBoard.Teal),
            ["output"] = c => EditorBoard.NodeCard(c, EditorBoard.Rose),
        };

        return Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: layout.Nodes,
            Edges: edges,
            NodeTypes: nodeTypes,
            Viewport: layout.Viewport,
            OnNodesChange: layout.OnNodesChange,
            OnViewportChange: layout.OnViewportChange,
            Options: new ReactorFlowOptions(ShowAlignmentGuides: true),
            Background: ReactorFlow.Background(ReactorFlowBackgroundVariant.Dots, gap: 26),
            Overlays: new[]
            {
                ReactorFlow.Controls(ReactorFlowCorner.BottomLeft),
                ReactorFlow.Panel(ReactorFlowCorner.TopLeft, Hint()),
            }));
    }

    private static Element Hint()
        => Border(
            VStack(2,
                TextBlock("Edges from port Links • layout persisted")
                    .FontSize(13)
                    .Foreground(new SolidColorBrush(Colors.White)),
                TextBlock("These edges come from ReactorFlow.DeriveEdges (no edge list). Drag a node or pan/zoom — the layout is written to a blob and restored when you switch boards.")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(210, 255, 255, 255))))
                .Margin(14, 10))
            .Background(new SolidColorBrush(Color.FromArgb(220, 40, 40, 48)))
            .CornerRadius(10);

    private static IReadOnlyList<ReactorFlowNode> Seed() => new List<ReactorFlowNode>
    {
        new("ingest", 120, 200, 170, 74, Type: "input", Data: "Ingest",
            Ports: new[]
            {
                new ReactorFlowPort("out", ReactorFlowPosition.Right,
                    Links: new[] { new ReactorFlowPortLink("transform", "in", Label: "raw") }),
            }),
        new("transform", 400, 200, 170, 74, Type: "step", Data: "Transform",
            Ports: new[]
            {
                new ReactorFlowPort("in", ReactorFlowPosition.Left),
                new ReactorFlowPort("out", ReactorFlowPosition.Right,
                    Links: new[] { new ReactorFlowPortLink("sink", "in", Label: "clean", Animated: true) }),
            }),
        new("sink", 680, 200, 170, 74, Type: "output", Data: "Sink",
            Ports: new[] { new ReactorFlowPort("in", ReactorFlowPosition.Left) }),
    };
}

internal sealed class EditorBoard : Component
{
    internal static readonly Color Indigo = Color.FromArgb(255, 92, 107, 192);
    internal static readonly Color Teal = Color.FromArgb(255, 0, 150, 136);
    internal static readonly Color Rose = Color.FromArgb(255, 216, 76, 112);

    public override Element Render()
    {
        (IReadOnlyList<ReactorFlowNode> nodes, Action<IReadOnlyList<ReactorFlowNode>> setNodes) = UseState(SeedNodes());
        (IReadOnlyList<ReactorFlowEdge> edges, Action<IReadOnlyList<ReactorFlowEdge>> setEdges) = UseState(SeedEdges());
        (string status, Action<string> setStatus) = UseState("ready");

        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["input"] = ctx => NodeCard(ctx, Indigo),
            ["counter"] = ctx => Component<CounterNode, CounterNodeProps>(new CounterNodeProps(ctx)),
            ["stats"] = ctx => NodeCard(ctx, Teal),
            ["output"] = ctx => NodeCard(ctx, Rose),
            ["group"] = ctx => GroupCard(ctx),
            ["resizable"] = ctx => ResizableCard(ctx),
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

        return Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: edges,
            NodeTypes: nodeTypes,
            EdgeTypes: edgeTypes,
            PortTypes: portTypes,
            OnNodesChange: changes => setNodes(ReactorFlow.ApplyNodeChanges(changes, nodes)),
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
            Options: new ReactorFlowOptions(
                ShowAlignmentGuides: true,
                OnlyRenderVisibleElements: true),
            Background: ReactorFlow.Background(ReactorFlowBackgroundVariant.Dots, gap: 26),
            Overlays: new[]
            {
                ReactorFlow.MiniMap(new ReactorFlowMiniMapOptions(
                    ReactorFlowCorner.BottomRight,
                    Pannable: true,
                    Zoomable: true,
                    NodesDraggable: true,
                    NodeColor: MiniMapTint,
                    NodeScale: n => n.Type == "group" ? 1.0 : 1.35)),
                ReactorFlow.Controls(ReactorFlowCorner.BottomLeft),
                ReactorFlow.Panel(ReactorFlowCorner.TopLeft, HeaderPanel(status)),
            }));
    }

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
