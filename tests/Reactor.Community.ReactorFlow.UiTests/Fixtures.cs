// Tier-2 fixtures: each mounts a ReactorFlow surface into the harness window and
// asserts against the real WinUI visual tree. Two starter fixtures are included —
// one pure "display" check and one "interaction" check — as templates for the
// cases we'll flesh out next.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using static Microsoft.UI.Reactor.Factories;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Reactor.Community.ReactorFlow.UiTests;

/// <summary>A single display/interaction scenario run against the harness window.</summary>
internal interface IFlowFixture
{
    string Name { get; }

    Task RunAsync(FlowTestHarness h);
}

/// <summary>The set of fixtures the runner executes, in order.</summary>
internal static class FlowFixtureRegistry
{
    public static IReadOnlyList<IFlowFixture> All { get; } = new IFlowFixture[]
    {
        new DisplayNodesAndEdgesFixture(),
        new CounterNodeInteractionFixture(),
        new ControlsInvokeZoomFixture(),
        new ControlsInteractivityLockFixture(),
        new ControlsExtraButtonAndVisibilityFixture(),
        new MiniMapPanFixture(),
        new MiniMapZoomFixture(),
        new MiniMapNodeDragFixture(),
        new SurfaceNodeDragFixture(),
        new SurfacePanFixture(),
        new SurfaceWheelZoomFixture(),
    };
}

/// <summary>
/// Display: two data-only nodes and one edge render as real WinUI content — the
/// default node renderer emits each node's <c>Data</c> as a TextBlock, and the
/// edge is drawn as a vector <c>Path</c>.
/// </summary>
internal sealed class DisplayNodesAndEdgesFixture : IFlowFixture
{
    public string Name => "Display_NodesAndEdgesRender";

    public async Task RunAsync(FlowTestHarness h)
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("a", 80, 80, 160, 60, Data: "Node A",
                Ports: new[] { new ReactorFlowPort("out", ReactorFlowPosition.Right) }),
            new("b", 380, 220, 160, 60, Data: "Node B",
                Ports: new[] { new ReactorFlowPort("in", ReactorFlowPosition.Left) }),
        };
        var edges = new List<ReactorFlowEdge> { new("e1", "a", "b", "out", "in") };

        await h.MountAsync(Component<ReactorFlow, ReactorFlowProps>(
            new ReactorFlowProps(Nodes: nodes, Edges: edges)));

        h.Check("node A label rendered", await h.WaitFor(() => h.FindText("Node A") is not null));
        h.Check("node B label rendered", await h.WaitFor(() => h.FindText("Node B") is not null));
        h.Check("edge drawn as a Path", await h.WaitFor(() => h.CountOf<Path>() >= 1));
    }
}

/// <summary>
/// Interaction: a node whose renderer is a stateful Reactor component. Invoking
/// its button through UIA increments local state and the label updates — proving
/// the harness can drive a real interaction and observe the re-render.
/// </summary>
internal sealed class CounterNodeInteractionFixture : IFlowFixture
{
    public string Name => "Interaction_CounterNodeIncrements";

    public async Task RunAsync(FlowTestHarness h)
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("counter", 120, 120, 200, 90, Type: "counter", Data: "Counter"),
        };
        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["counter"] = _ => Component<CounterNode>(),
        };

        await h.MountAsync(Component<ReactorFlow, ReactorFlowProps>(
            new ReactorFlowProps(
                Nodes: nodes,
                Edges: Array.Empty<ReactorFlowEdge>(),
                NodeTypes: nodeTypes)));

        h.Check("counter starts at 0", await h.WaitFor(() => h.FindText("Clicked 0\u00d7") is not null));

        bool invoked = h.InvokeByAutomationName("Increment counter");
        h.Check("increment button was invokable", invoked);

        h.Check("counter shows 1 after invoke", await h.WaitFor(() => h.FindText("Clicked 1\u00d7") is not null));
    }
}

/// <summary>A stateful node renderer used by the interaction fixture.</summary>
internal sealed class CounterNode : Component
{
    public override Element Render()
    {
        (int count, Action<int> setCount) = UseState(0);

        return Border(
                Button($"Clicked {count}\u00d7", () => setCount(count + 1))
                    .AutomationName("Increment counter"))
            .Background(new SolidColorBrush(Color.FromArgb(255, 92, 107, 192)))
            .CornerRadius(10);
    }
}

// ─── Controlled-surface interaction fixtures ───────────────────────────────────
// The fixtures below drive REAL interactions (UIA-invoke on the Controls overlay,
// and SendInput pointer gestures for mini-map pan/zoom/node-drag and surface
// pan/node-drag/wheel-zoom). They host ReactorFlow inside a small controlled
// wrapper (ControlledFlow) that folds every OnViewportChange / OnNodesChange back
// into state and mirrors the committed nodes + viewport into a FlowProbe so the
// fixture can assert on what the interaction actually produced.

/// <summary>Observable mirror of a controlled surface's committed state + callback counts.</summary>
internal sealed class FlowProbe
{
    public IReadOnlyList<ReactorFlowNode> Nodes { get; set; } = Array.Empty<ReactorFlowNode>();

    public ReactorFlowViewport Viewport { get; set; } = new(0, 0, 1);

    public int ViewportChanges { get; set; }

    public int NodeChanges { get; set; }

    public IReadOnlyList<string> LastNodeChangeIds { get; set; } = Array.Empty<string>();

    public ReactorFlowNode? Node(string id)
    {
        foreach (ReactorFlowNode n in Nodes)
        {
            if (n.Id == id)
            {
                return n;
            }
        }

        return null;
    }
}

internal sealed record ControlledFlowProps(
    IReadOnlyList<ReactorFlowNode> InitialNodes,
    IReadOnlyList<ReactorFlowEdge> Edges,
    FlowProbe Probe,
    ReactorFlowOptions? Options = null,
    IReadOnlyList<Element>? Overlays = null,
    ReactorFlowViewport? InitialViewport = null);

/// <summary>
/// A controlled ReactorFlow host: keeps nodes + viewport in state, feeds them back
/// into the surface, applies interactive edits through the public change helpers,
/// and mirrors the committed state into <see cref="ControlledFlowProps.Probe"/>
/// from an effect (never during render).
/// </summary>
internal sealed class ControlledFlow : Component<ControlledFlowProps>
{
    public override Element Render()
    {
        (IReadOnlyList<ReactorFlowNode> nodes, Action<IReadOnlyList<ReactorFlowNode>> setNodes) =
            UseState(Props.InitialNodes);
        (ReactorFlowViewport viewport, Action<ReactorFlowViewport> setViewport) =
            UseState(Props.InitialViewport ?? new ReactorFlowViewport(0, 0, 1));

        UseEffect(
            () =>
            {
                Props.Probe.Nodes = nodes;
                Props.Probe.Viewport = viewport;
                return () => { };
            },
            nodes,
            viewport);

        return Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: Props.Edges,
            Options: Props.Options,
            Viewport: viewport,
            Overlays: Props.Overlays,
            OnViewportChange: vp =>
            {
                Props.Probe.ViewportChanges++;
                setViewport(vp);
            },
            OnNodesChange: changes =>
            {
                Props.Probe.NodeChanges++;
                Props.Probe.LastNodeChangeIds = changes.Select(c => c.Id).ToList();
                setNodes(ReactorFlow.ApplyNodeChanges(changes, nodes));
            }));
    }
}

/// <summary>Two spread-out nodes + one edge — the shared bed for the interaction fixtures.</summary>
internal static class FlowScenes
{
    public static List<ReactorFlowNode> TwoNodes() => new()
    {
        new("a", 60, 60, 160, 60, Data: "Node A",
            Ports: new[] { new ReactorFlowPort("out", ReactorFlowPosition.Right) }),
        new("b", 520, 360, 160, 60, Data: "Node B",
            Ports: new[] { new ReactorFlowPort("in", ReactorFlowPosition.Left) }),
    };

    public static List<ReactorFlowEdge> OneEdge() => new()
    {
        new("e1", "a", "b", "out", "in"),
    };
}

/// <summary>
/// Interaction: the Controls overlay's Zoom-in / Zoom-out / Fit-view buttons are
/// UIA-invokable and each drives the surface viewport through OnViewportChange.
/// </summary>
internal sealed class ControlsInvokeZoomFixture : IFlowFixture
{
    public string Name => "Interaction_ControlsZoomInvoke";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();
        var overlays = new List<Element> { ReactorFlow.Controls() };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe,
            Overlays: overlays)));

        h.Check("Zoom-in button present", await h.WaitFor(() =>
            h.FindByAutomationName("Zoom in") is not null));

        double baseZoom = probe.Viewport.Zoom;
        h.Check("Zoom in invokable", h.InvokeByAutomationName("Zoom in"));
        bool zoomedIn = await h.WaitFor(() => probe.Viewport.Zoom > baseZoom + 1e-6);
        h.Check("Zoom in raised viewport zoom", zoomedIn);

        double afterIn = probe.Viewport.Zoom;
        h.Check("Zoom out invokable", h.InvokeByAutomationName("Zoom out"));
        h.Check("Zoom out lowered viewport zoom", await h.WaitFor(() => probe.Viewport.Zoom < afterIn - 1e-6));

        int before = probe.ViewportChanges;
        h.Check("Fit view invokable", h.InvokeByAutomationName("Fit view"));
        h.Check("Fit view reported a viewport change", await h.WaitFor(() => probe.ViewportChanges > before));
    }
}

/// <summary>
/// Interaction: the Controls "interactivity lock" button (React Flow's interactive
/// toggle). Invoking it engages the surface lock — pane pan / wheel-zoom freeze
/// while the zoom buttons keep working.
/// </summary>
/// <remarks>
/// This fixture deliberately does NOT assert that the button's UIA name flips to
/// "Unlock interactivity" (or that a second invoke unlocks the surface). The lock
/// lives in the surface's internal UseState, and the Controls overlay consumes it
/// through context. When only that internal state changes, the surface re-renders
/// but re-emits the caller-supplied overlay element instances unchanged. Reactor's
/// reconciler skips reference-equal elements (Element.ShallowEquals short-circuits
/// on ReferenceEquals) BEFORE evaluating whether a consumed context changed, so the
/// overlay subtree is never re-rendered and the button never relabels. That is a
/// known Reactor-core divergence, tracked separately for an upstream fix; asserting
/// the relabel here would only pin a framework bug into the suite.
/// </remarks>
internal sealed class ControlsInteractivityLockFixture : IFlowFixture
{
    public string Name => "Interaction_ControlsInteractivityLock";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();
        var overlays = new List<Element> { ReactorFlow.Controls() };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe,
            Overlays: overlays)));

        // Interactive by default -> the button offers to LOCK.
        h.Check("lock button present while interactive",
            await h.WaitFor(() => h.FindByAutomationName("Lock interactivity") is not null));

        // Baseline: the pane pans before locking.
        int changesBeforeLock = probe.ViewportChanges;
        await h.DragElementByAsync(h.Window.Content, 120, 80, fracX: 0.45, fracY: 0.7);
        h.Check("pane pans before locking",
            await h.WaitFor(() => probe.ViewportChanges > changesBeforeLock));

        // Engage the lock.
        h.Check("lock invokable", h.InvokeByAutomationName("Lock interactivity"));

        // Zoom commands keep working even while locked.
        double baseZoom = probe.Viewport.Zoom;
        h.Check("zoom in still invokable while locked", h.InvokeByAutomationName("Zoom in"));
        h.Check("zoom in still zooms while locked", await h.WaitFor(() => probe.Viewport.Zoom > baseZoom + 1e-6));

        // But a pane pan is frozen: the same drag produces no viewport change.
        int changesWhileLocked = probe.ViewportChanges;
        await h.DragElementByAsync(h.Window.Content, 120, 80, fracX: 0.45, fracY: 0.7);
        h.Check("pane pan frozen while locked", probe.ViewportChanges == changesWhileLocked);
    }
}

/// <summary>
/// Interaction: a custom Controls button (ReactorFlow.ControlButton via extraButtons)
/// renders alongside the built-ins, invokes its action, and the show* flags hide the
/// built-in buttons when disabled.
/// </summary>
internal sealed class ControlsExtraButtonAndVisibilityFixture : IFlowFixture
{
    public string Name => "Interaction_ControlsExtraButtonAndVisibility";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();
        bool customClicked = false;
        var extra = new List<Element>
        {
            ReactorFlow.ControlButton(Icon(FontIcon("\uE72E")), "Custom action", () => customClicked = true),
        };
        var overlays = new List<Element>
        {
            ReactorFlow.Controls(showZoom: false, showFitView: false, showInteractive: false, extraButtons: extra),
        };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe,
            Overlays: overlays)));

        h.Check("custom control button present",
            await h.WaitFor(() => h.FindByAutomationName("Custom action") is not null));
        h.Check("built-in zoom hidden when showZoom:false", h.FindByAutomationName("Zoom in") is null);
        h.Check("built-in fit hidden when showFitView:false", h.FindByAutomationName("Fit view") is null);
        h.Check("interactivity lock hidden when showInteractive:false",
            h.FindByAutomationName("Lock interactivity") is null);

        h.Check("custom button invokable", h.InvokeByAutomationName("Custom action"));
        h.Check("custom button fired its action", await h.WaitFor(() => customClicked));
    }
}

/// <summary>Interaction: clicking the pannable mini-map recenters the surface viewport.</summary>
internal sealed class MiniMapPanFixture : IFlowFixture
{
    public string Name => "Interaction_MiniMapPan";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();
        var overlays = new List<Element>
        {
            ReactorFlow.MiniMap(new ReactorFlowMiniMapOptions(Pannable: true)),
        };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe,
            Overlays: overlays)));

        var mini = await h.WaitForValue(() => h.FindMiniMapCanvas());
        h.Check("mini-map canvas present", mini is not null);
        if (mini is null)
        {
            return;
        }

        ReactorFlowViewport before = probe.Viewport;
        int changesBefore = probe.ViewportChanges;

        // Drag across the mini-map (press + moves bubble from the hit-testable surface
        // up to the Canvas pan handler, which recenters the viewport on the pointer).
        await h.DragElementByAsync(mini, -36, -28);

        h.Check("mini-map pan reported a viewport change",
            await h.WaitFor(() => probe.ViewportChanges > changesBefore));
        h.Check("mini-map pan moved the viewport",
            await h.WaitFor(() =>
                Math.Abs(probe.Viewport.X - before.X) > 1 || Math.Abs(probe.Viewport.Y - before.Y) > 1));
    }
}

/// <summary>Interaction: scrolling the wheel over the zoomable mini-map changes surface zoom.</summary>
internal sealed class MiniMapZoomFixture : IFlowFixture
{
    public string Name => "Interaction_MiniMapZoom";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();
        var overlays = new List<Element>
        {
            ReactorFlow.MiniMap(new ReactorFlowMiniMapOptions(Zoomable: true)),
        };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe,
            Overlays: overlays)));

        var mini = await h.WaitForValue(() => h.FindMiniMapCanvas());
        h.Check("mini-map canvas present", mini is not null);
        if (mini is null)
        {
            return;
        }

        double baseZoom = probe.Viewport.Zoom;
        await h.WheelOverElementAsync(mini, 120);
        h.Check("mini-map wheel-up raised zoom", await h.WaitFor(() => probe.Viewport.Zoom > baseZoom + 1e-6));

        double afterUp = probe.Viewport.Zoom;
        await h.WheelOverElementAsync(mini, -120);
        h.Check("mini-map wheel-down lowered zoom", await h.WaitFor(() => probe.Viewport.Zoom < afterUp - 1e-6));
    }
}

/// <summary>Interaction: dragging a node rect inside the mini-map moves that world node.</summary>
internal sealed class MiniMapNodeDragFixture : IFlowFixture
{
    public string Name => "Interaction_MiniMapNodeDrag";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();
        var overlays = new List<Element>
        {
            ReactorFlow.MiniMap(new ReactorFlowMiniMapOptions(NodesDraggable: true)),
        };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe,
            Overlays: overlays)));

        bool haveRects = await h.WaitFor(() => h.MiniMapNodeRects().Count >= 1);
        h.Check("mini-map node rects present", haveRects);
        if (!haveRects)
        {
            return;
        }

        Microsoft.UI.Xaml.Shapes.Rectangle rect = h.MiniMapNodeRects()[0];
        ReactorFlowNode? nodeA = probe.Node("a");
        ReactorFlowNode? nodeB = probe.Node("b");
        double beforeA = nodeA?.X ?? 0;
        double beforeB = nodeB?.X ?? 0;

        await h.DragElementByAsync(rect, 24, 24);

        bool moved = await h.WaitFor(() =>
            probe.LastNodeChangeIds.Count > 0 &&
            probe.NodeChanges > 0 &&
            ((probe.Node("a") is { } a && Math.Abs(a.X - beforeA) > 1) ||
             (probe.Node("b") is { } b && Math.Abs(b.X - beforeB) > 1)));
        h.Check("mini-map node drag reported a node change", probe.NodeChanges > 0);
        h.Check("mini-map node drag moved a world node", moved);
    }
}

/// <summary>Interaction: dragging a node on the main surface repositions it via OnNodesChange.</summary>
internal sealed class SurfaceNodeDragFixture : IFlowFixture
{
    public string Name => "Interaction_SurfaceNodeDrag";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe)));

        var label = await h.WaitForValue(() => h.FindText("Node A"));
        h.Check("node A label present", label is not null);
        if (label is null)
        {
            return;
        }

        double beforeX = probe.Node("a")?.X ?? 0;
        double beforeY = probe.Node("a")?.Y ?? 0;

        await h.DragElementByAsync(label, 90, 60);

        h.Check("surface node drag reported a node change",
            await h.WaitFor(() => probe.NodeChanges > 0 && probe.LastNodeChangeIds.Contains("a")));
        h.Check("surface node drag moved node A",
            await h.WaitFor(() =>
                probe.Node("a") is { } a &&
                (Math.Abs(a.X - beforeX) > 1 || Math.Abs(a.Y - beforeY) > 1)));
    }
}

/// <summary>Interaction: dragging empty pane space pans the surface viewport (PanOnDrag).</summary>
internal sealed class SurfacePanFixture : IFlowFixture
{
    public string Name => "Interaction_SurfacePan";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe)));

        h.Check("surface rendered", await h.WaitFor(() => h.FindText("Node A") is not null));

        ReactorFlowViewport before = probe.Viewport;
        int changesBefore = probe.ViewportChanges;

        // Drag over an empty region (lower-mid area, clear of both nodes and the corner overlays).
        await h.DragElementByAsync(h.Window.Content, 120, 80, fracX: 0.45, fracY: 0.7);

        h.Check("surface pan reported a viewport change",
            await h.WaitFor(() => probe.ViewportChanges > changesBefore));
        h.Check("surface pan moved the viewport",
            await h.WaitFor(() =>
                Math.Abs(probe.Viewport.X - before.X) > 1 || Math.Abs(probe.Viewport.Y - before.Y) > 1));
    }
}

/// <summary>Interaction: scrolling the wheel over empty pane space zooms the surface (ZoomOnScroll).</summary>
internal sealed class SurfaceWheelZoomFixture : IFlowFixture
{
    public string Name => "Interaction_SurfaceWheelZoom";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe)));

        h.Check("surface rendered", await h.WaitFor(() => h.FindText("Node A") is not null));

        double baseZoom = probe.Viewport.Zoom;
        await h.WheelOverElementAsync(h.Window.Content, 120, fracX: 0.45, fracY: 0.7);
        h.Check("surface wheel-up raised zoom", await h.WaitFor(() => probe.Viewport.Zoom > baseZoom + 1e-6));

        double afterUp = probe.Viewport.Zoom;
        await h.WheelOverElementAsync(h.Window.Content, -120, fracX: 0.45, fracY: 0.7);
        h.Check("surface wheel-down lowered zoom", await h.WaitFor(() => probe.Viewport.Zoom < afterUp - 1e-6));
    }
}
