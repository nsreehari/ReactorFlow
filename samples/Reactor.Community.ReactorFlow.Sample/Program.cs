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

internal sealed class SampleApp : Component
{
    private static readonly Color Indigo = Color.FromArgb(255, 92, 107, 192);
    private static readonly Color Teal = Color.FromArgb(255, 0, 150, 136);
    private static readonly Color Rose = Color.FromArgb(255, 216, 76, 112);

    public override Element Render()
    {
        (IReadOnlyList<ReactorFlowNode> nodes, Action<IReadOnlyList<ReactorFlowNode>> setNodes) = UseState(SeedNodes());
        (IReadOnlyList<ReactorFlowEdge> edges, Action<IReadOnlyList<ReactorFlowEdge>> setEdges) = UseState(SeedEdges());

        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["input"] = ctx => NodeCard(ctx, Indigo),
            ["counter"] = ctx => Component<CounterNode, CounterNodeProps>(new CounterNodeProps(ctx)),
            ["stats"] = ctx => NodeCard(ctx, Teal),
            ["output"] = ctx => NodeCard(ctx, Rose),
        };

        return Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: edges,
            NodeTypes: nodeTypes,
            OnNodesChange: changes => setNodes(ReactorFlow.ApplyNodeChanges(changes, nodes)),
            OnEdgesChange: changes => setEdges(ReactorFlow.ApplyEdgeChanges(changes, edges)),
            OnConnect: connection => setEdges(AddEdge(edges, connection)),
            IsValidConnection: connection => connection.Source != connection.Target,
            Background: ReactorFlow.Background(ReactorFlowBackgroundVariant.Dots, gap: 26),
            Overlays: new[]
            {
                ReactorFlow.MiniMap(ReactorFlowCorner.BottomRight),
                ReactorFlow.Controls(ReactorFlowCorner.BottomLeft),
                ReactorFlow.Panel(ReactorFlowCorner.TopLeft, HeaderPanel()),
            }));
    }

    private static Element NodeCard(ReactorFlowNodeContext ctx, Color accent)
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

    private static Element HeaderPanel()
        => Border(
            VStack(2,
                TextBlock("Reactor.Community.ReactorFlow")
                    .FontSize(15)
                    .Foreground(new SolidColorBrush(Colors.White)),
                TextBlock("Drag nodes • scroll to zoom • drag a port to connect • click a node/edge then Delete")
                    .FontSize(11)
                    .Foreground(new SolidColorBrush(Color.FromArgb(210, 255, 255, 255))))
                .Margin(14, 10))
            .Background(new SolidColorBrush(Color.FromArgb(220, 40, 40, 48)))
            .CornerRadius(10);

    private static ReactorFlowPort Port(string id, ReactorFlowPosition side)
        => new(id, side);

    private static IReadOnlyList<ReactorFlowNode> SeedNodes() => new List<ReactorFlowNode>
    {
        new("input", 90, 250, 180, 78, Type: "input", Data: "Input source",
            Ports: new[] { Port("out", ReactorFlowPosition.Right), Port("aux", ReactorFlowPosition.Bottom) }),
        new("counter", 380, 130, 200, 104, Type: "counter", Data: "Interactive",
            Ports: new[]
            {
                Port("in", ReactorFlowPosition.Left),
                Port("out", ReactorFlowPosition.Right),
                Port("top", ReactorFlowPosition.Top),
            }),
        new("stats", 380, 360, 180, 78, Type: "stats", Data: "Stats panel",
            Ports: new[] { Port("in", ReactorFlowPosition.Left), Port("out", ReactorFlowPosition.Right) }),
        new("output", 690, 250, 180, 78, Type: "output", Data: "Output sink",
            Ports: new[] { Port("in", ReactorFlowPosition.Left), Port("note", ReactorFlowPosition.Top) }),
    };

    private static IReadOnlyList<ReactorFlowEdge> SeedEdges() => new List<ReactorFlowEdge>
    {
        new("e1", "input", "counter", "out", "in", Label: "flow"),
        new("e2", "input", "stats", "aux", "in", Kind: ReactorFlowEdgeKind.SmoothStep, Label: "aux"),
        new("e3", "counter", "output", "out", "in", Animated: true, Label: "count"),
        new("e4", "stats", "output", "out", "note", Kind: ReactorFlowEdgeKind.Step),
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
