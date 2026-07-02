// Tier-2 fixtures: each mounts a ReactorFlow surface into the harness window and
// asserts against the real WinUI visual tree. Two starter fixtures are included —
// one pure "display" check and one "interaction" check — as templates for the
// cases we'll flesh out next.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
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
        new NodeAutoHeightFixture(),
        new ControlsInvokeZoomFixture(),
        new FocusNodeFixture(),
        new ControlsInteractivityLockFixture(),
        new ControlsExtraButtonAndVisibilityFixture(),
        new MiniMapPanFixture(),
        new MiniMapZoomFixture(),
        new MiniMapNodeDragFixture(),
        new SurfaceNodeDragFixture(),
        new SurfacePanFixture(),
        new SurfaceWheelZoomFixture(),

        new EdgeKindPathVariantsFixture(),
        new HelperBuildersRenderFixture(),
        new NodeSelectionFixture(),
        new EdgeClickSelectFixture(),
        new EdgeConnectFixture(),
        new EdgeDeleteFixture(),
        new MarqueeSelectionFixture(),
        new NodeResizerDragFixture(),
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

/// <summary>
/// Display/layout: a custom node renderer whose intrinsic content is taller than the seeded node
/// height should be able to expand the committed node height after the first layout pass.
/// This guards against regressions where ReactorFlow hard-clamps renderer output to the input
/// height and prevents content-driven sizing.
/// </summary>
internal sealed class NodeAutoHeightFixture : IFlowFixture
{
    public string Name => "Display_NodeAutoHeightExpandsToContent";

    public async Task RunAsync(FlowTestHarness h)
    {
        const double seededHeight = 40;

        var probe = new FlowProbe();
        var nodes = new List<ReactorFlowNode>
        {
            new("auto", 80, 80, 220, seededHeight, Type: "tall", Data: "Tall node"),
        };

        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["tall"] = _ => Component<TallMeasuredNode>(),
        };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(
            new ControlledFlowProps(
                InitialNodes: nodes,
                Edges: Array.Empty<ReactorFlowEdge>(),
                Probe: probe,
                NodeTypes: nodeTypes)));

        h.Check("tall node body rendered", await h.WaitFor(() => h.FindText("Tall node") is not null));
        h.Check(
            "node height expands beyond seeded height",
            await h.WaitFor(() => probe.Node("auto") is { Height: > seededHeight + 20 }));
    }
}

internal sealed class TallMeasuredNode : Component
{
    public override Element Render()
        => Border(
                VStack(8,
                    TextBlock("Tall node").FontSize(14),
                    TextBlock("Line 2").FontSize(14),
                    TextBlock("Line 3").FontSize(14),
                    TextBlock("Line 4").FontSize(14))
                .Margin(12))
            .Background(new SolidColorBrush(Color.FromArgb(255, 92, 107, 192)))
            .CornerRadius(10);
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

    public IReadOnlyList<ReactorFlowEdge> Edges { get; set; } = Array.Empty<ReactorFlowEdge>();

    public int EdgeChanges { get; set; }

    public IReadOnlyList<string> LastEdgeChangeIds { get; set; } = Array.Empty<string>();

    public int ConnectCount { get; set; }

    public ReactorFlowConnection? LastConnection { get; set; }

    public int ReconnectCount { get; set; }

    public int NodeClicks { get; set; }

    public string? LastNodeClickId { get; set; }

    public int EdgeClicks { get; set; }

    public string? LastEdgeClickId { get; set; }

    public int SelectionChanges { get; set; }

    public IReadOnlyList<string> LastSelection { get; set; } = Array.Empty<string>();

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
    IReadOnlyDictionary<string, Func<ReactorFlowNodeContext, Element>>? NodeTypes = null,
    ReactorFlowOptions? Options = null,
    IReadOnlyList<Element>? Overlays = null,
    ReactorFlowViewport? InitialViewport = null,
    bool EnableConnect = false);

/// <summary>
/// A controlled ReactorFlow host: keeps nodes + edges + viewport in state, feeds them
/// back into the surface, applies interactive edits through the public change helpers,
/// and mirrors the committed state + every callback into <see cref="ControlledFlowProps.Probe"/>
/// from an effect (never during render).
/// </summary>
internal sealed class ControlledFlow : Component<ControlledFlowProps>
{
    public override Element Render()
    {
        (IReadOnlyList<ReactorFlowNode> nodes, Action<IReadOnlyList<ReactorFlowNode>> setNodes) =
            UseState(Props.InitialNodes);
        (IReadOnlyList<ReactorFlowEdge> edges, Action<IReadOnlyList<ReactorFlowEdge>> setEdges) =
            UseState(Props.Edges);
        (ReactorFlowViewport viewport, Action<ReactorFlowViewport> setViewport) =
            UseState(Props.InitialViewport ?? new ReactorFlowViewport(0, 0, 1));

        UseEffect(
            () =>
            {
                Props.Probe.Nodes = nodes;
                Props.Probe.Edges = edges;
                Props.Probe.Viewport = viewport;
                return () => { };
            },
            nodes,
            edges,
            viewport);

        return Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: edges,
            NodeTypes: Props.NodeTypes,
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
            },
            OnEdgesChange: changes =>
            {
                Props.Probe.EdgeChanges++;
                Props.Probe.LastEdgeChangeIds = changes.Select(c => c.Id).ToList();
                setEdges(ReactorFlow.ApplyEdgeChanges(changes, edges));
            },
            OnNodeClick: id =>
            {
                Props.Probe.NodeClicks++;
                Props.Probe.LastNodeClickId = id;
            },
            OnEdgeClick: id =>
            {
                Props.Probe.EdgeClicks++;
                Props.Probe.LastEdgeClickId = id;
            },
            OnSelectionChange: ids =>
            {
                Props.Probe.SelectionChanges++;
                Props.Probe.LastSelection = ids.ToList();
            },
            OnConnect: Props.EnableConnect
                ? conn =>
                {
                    Props.Probe.ConnectCount++;
                    Props.Probe.LastConnection = conn;
                    string id = $"c-{conn.Source}:{conn.SourcePort}->{conn.Target}:{conn.TargetPort}";
                    setEdges(edges.Append(new ReactorFlowEdge(id, conn.Source, conn.Target, conn.SourcePort, conn.TargetPort)).ToList());
                }
                : null,
            OnReconnect: (edgeId, conn) =>
            {
                Props.Probe.ReconnectCount++;
                setEdges(edges
                    .Select(e => e.Id == edgeId
                        ? e with { Source = conn.Source, SourcePort = conn.SourcePort, Target = conn.Target, TargetPort = conn.TargetPort }
                        : e)
                    .ToList());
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

    // A compact two-node scene that stays fully on-screen even at 200% DPI (where the harness
    // window's client area is only ~512x340 DIP). Node "b" in FlowScenes.TwoNodes sits at (520,360)
    // which is off-screen at 2.0 scale — fine for the fixtures that only touch node "a", but
    // precise port/edge/second-node interactions need every target visible.
    public static List<ReactorFlowNode> TwoNodesCompact() => new()
    {
        new("a", 40, 40, 140, 50, Data: "Node A",
            Ports: new[] { new ReactorFlowPort("out", ReactorFlowPosition.Right) }),
        new("b", 300, 200, 140, 50, Data: "Node B",
            Ports: new[] { new ReactorFlowPort("in", ReactorFlowPosition.Left) }),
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
/// Interaction: a node descendant reads the ambient flow context and calls
/// <c>ctx.FocusNode(id)</c> declaratively (no new prop plumbing). Focusing a far,
/// single node reframes the surface with the shared fit-view math — a lone small
/// node clamps to max zoom and the viewport translates to bring it to center.
/// </summary>
/// <remarks>
/// The focus trigger lives in a NODE renderer (not a caller-supplied overlay) on
/// purpose: node renderers are re-invoked every surface render, so the button always
/// captures the latest context value (with a measured pane). A caller-supplied overlay
/// element would be reference-equal across renders and skipped by the reconciler
/// (the same divergence documented on ControlsInteractivityLockFixture), leaving it
/// pinned to the first render's zero-size pane where FocusNode early-returns.
/// </remarks>
internal sealed class FocusNodeFixture : IFlowFixture
{
    public string Name => "Interaction_FocusNodeFramesSingleNode";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();
        var nodes = new List<ReactorFlowNode>
        {
            new("a", 40, 40, 180, 70, Type: "focuser", Data: "Focus me"),
            new("b", 600, 400, 160, 60, Data: "Far node"),
        };
        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["focuser"] = _ => Component<FocusButtonNode, FocusButtonNodeProps>(new FocusButtonNodeProps("b")),
        };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: nodes,
            Edges: Array.Empty<ReactorFlowEdge>(),
            Probe: probe,
            NodeTypes: nodeTypes)));

        h.Check("focus button present",
            await h.WaitFor(() => h.FindByAutomationName("Focus target") is not null));

        // Baseline: identity viewport (no fit-on-init).
        h.Check("viewport starts at identity",
            Math.Abs(probe.Viewport.Zoom - 1) < 1e-6 && Math.Abs(probe.Viewport.X) < 1e-6);

        int before = probe.ViewportChanges;
        h.Check("focus button invokable", h.InvokeByAutomationName("Focus target"));

        // FocusNode frames node "b" with the fit-view math.
        h.Check("focus reported a viewport change",
            await h.WaitFor(() => probe.ViewportChanges > before));
        h.Check("focus clamps to max zoom for a single small node",
            await h.WaitFor(() => Math.Abs(probe.Viewport.Zoom - 2.0) < 1e-6));
        // Centering a far node (world ~680,430) requires a strongly negative translation.
        h.Check("focus translates to bring the far node to center", probe.Viewport.X < -100);
    }
}

/// <summary>A node renderer that focuses another node through the ambient flow context.</summary>
internal sealed record FocusButtonNodeProps(string TargetId);

internal sealed class FocusButtonNode : Component<FocusButtonNodeProps>
{
    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        return Border(
            Button("Focus target", () => ctx.FocusNode(Props.TargetId))
                .AutomationName("Focus target"))
            .Background(new SolidColorBrush(Color.FromArgb(255, 92, 107, 192)))
            .CornerRadius(10);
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

// ─── Edge-path / helper-builder / advanced-interaction fixtures ─────────────────
// The fixtures below close the remaining Tier-2 coverage gaps: the edge-kind path
// builders, the overlay / node helper builders (Handle, NodeToolbar, NodeResizer,
// Panel, Background, BaseEdge, EdgeLabelRenderer), and the interaction surface for
// node selection, edge click/select, port-to-port connect, delete, and marquee
// multi-select. They all drive real WinUI input through the harness.

/// <summary>
/// Edge routing: every <see cref="ReactorFlowEdgeKind"/> produces a real geometry from the
/// public path builders, and a surface with one edge per kind draws each as a vector <c>Path</c>.
/// </summary>
internal sealed class EdgeKindPathVariantsFixture : IFlowFixture
{
    public string Name => "Edge_KindPathVariants";

    public async Task RunAsync(FlowTestHarness h)
    {
        // Direct path-builder calls (need the XAML runtime, so this is Tier-2 only).
        var source = new Point(0, 0);
        var target = new Point(200, 120);
        foreach (ReactorFlowEdgeKind kind in Enum.GetValues<ReactorFlowEdgeKind>())
        {
            ReactorFlowEdgePath path = ReactorFlow.GetEdgePath(
                kind, source, ReactorFlowPosition.Right, target, ReactorFlowPosition.Left, cornerRadius: 12);
            h.Check($"{kind} builds a geometry", path.Geometry is not null);
            h.Check($"{kind} tip is finite", double.IsFinite(path.Tip.X) && double.IsFinite(path.Tip.Y));
        }

        h.Check("GetBezierPath builds a geometry",
            ReactorFlow.GetBezierPath(source, ReactorFlowPosition.Right, target, ReactorFlowPosition.Left).Geometry is not null);
        h.Check("GetSmoothStepPath builds a geometry",
            ReactorFlow.GetSmoothStepPath(source, ReactorFlowPosition.Right, target, ReactorFlowPosition.Left).Geometry is not null);
        h.Check("GetStepPath builds a geometry",
            ReactorFlow.GetStepPath(source, ReactorFlowPosition.Right, target, ReactorFlowPosition.Left).Geometry is not null);
        h.Check("GetStraightPath builds a geometry",
            ReactorFlow.GetStraightPath(source, target).Geometry is not null);

        // Render one edge of each kind between the same two ports + a lines background pattern.
        var nodes = new List<ReactorFlowNode>
        {
            new("a", 80, 80, 160, 60, Data: "Node A",
                Ports: new[] { new ReactorFlowPort("out", ReactorFlowPosition.Right) }),
            new("b", 460, 300, 160, 60, Data: "Node B",
                Ports: new[] { new ReactorFlowPort("in", ReactorFlowPosition.Left) }),
        };
        ReactorFlowEdgeKind[] kinds = Enum.GetValues<ReactorFlowEdgeKind>();
        var edges = kinds
            .Select((k, i) => new ReactorFlowEdge($"e{i}", "a", "b", "out", "in", Kind: k))
            .ToList();

        await h.MountAsync(Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: edges,
            Background: ReactorFlow.Background(ReactorFlowBackgroundVariant.Lines))));

        h.Check("both node labels rendered", await h.WaitFor(() => h.FindText("Node A") is not null && h.FindText("Node B") is not null));
        h.Check("one path per edge kind rendered", await h.WaitFor(() => h.CountOf<Path>() >= kinds.Length));

        // NOTE: the Background builder is included above to exercise its construction + placement in
        // the layer stack, but its rendered grid is intentionally NOT asserted here. The pattern only
        // draws once it observes a non-zero pane size through ReactorFlowContext, and a statically
        // passed overlay/background element that consumes a changed context is skipped by Reactor's
        // reference-equal element short-circuit (the same reconciler limitation documented for the
        // interactivity-lock relabel). Asserting the drawn lines would make this fixture flaky on that
        // known-bug boundary rather than on ReactorFlow behavior.
    }
}

/// <summary>
/// Helper builders: a custom node renderer composes <see cref="ReactorFlow.Handle"/>,
/// <see cref="ReactorFlow.NodeToolbar"/> and <see cref="ReactorFlow.NodeResizer"/>; the surface
/// hosts a <see cref="ReactorFlow.Panel"/> overlay; and a custom edge renderer composes
/// <see cref="ReactorFlow.BaseEdge"/> with <see cref="ReactorFlow.EdgeLabelRenderer"/>. Each
/// materializes into the real visual tree.
/// </summary>
internal sealed class HelperBuildersRenderFixture : IFlowFixture
{
    public string Name => "Builders_HelperElementsRender";

    public async Task RunAsync(FlowTestHarness h)
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("n", 100, 100, 180, 80, Type: "custom", Data: "HNode"),
            new("m", 460, 320, 180, 80, Type: "custom", Data: "HNode2"),
        };
        var edges = new List<ReactorFlowEdge> { new("e1", "n", "m", Type: "labeled") };

        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["custom"] = ctx =>
            {
                string label = ctx.Data?.ToString() ?? ctx.Id;
                return Canvas(
                        Border(TextBlock(label)
                                .Foreground(new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)))
                                .Margin(12, 8))
                            .Background(new SolidColorBrush(Color.FromArgb(255, 60, 64, 72)))
                            .CornerRadius(8)
                            .Width(ctx.Width)
                            .Height(ctx.Height),
                        ReactorFlow.Handle(ReactorFlowPosition.Right),
                        ReactorFlow.NodeToolbar(ctx, TextBlock("Toolbar")
                            .Foreground(new SolidColorBrush(Color.FromArgb(255, 255, 255, 255))), isVisible: true),
                        ReactorFlow.NodeResizer(ctx, visibleWhenSelectedOnly: false))
                    .Width(ctx.Width)
                    .Height(ctx.Height);
            },
        };

        var edgeTypes = new Dictionary<string, Func<ReactorFlowEdgeContext, Element>>
        {
            ["labeled"] = ectx => Canvas(
                ReactorFlow.BaseEdge(ectx),
                ReactorFlow.EdgeLabelRenderer(ectx, Border(TextBlock("EdgeLbl")
                        .Foreground(new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)))
                        .Margin(4, 2))
                    .Background(new SolidColorBrush(Color.FromArgb(255, 40, 44, 52)))
                    .CornerRadius(4))),
        };

        await h.MountAsync(Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: edges,
            NodeTypes: nodeTypes,
            EdgeTypes: edgeTypes,
            Overlays: new[] { ReactorFlow.Panel(ReactorFlowCorner.TopRight, TextBlock("PanelContent")) })));

        h.Check("custom node body rendered", await h.WaitFor(() => h.FindText("HNode") is not null));
        h.Check("node toolbar rendered", await h.WaitFor(() => h.FindText("Toolbar") is not null));
        h.Check("panel overlay rendered", await h.WaitFor(() => h.FindText("PanelContent") is not null));
        h.Check("custom edge label rendered", await h.WaitFor(() => h.FindText("EdgeLbl") is not null));
        h.Check("base edge drawn as a Path", await h.WaitFor(() => h.CountOf<Path>() >= 1));
        h.Check("handle dots materialized", await h.WaitFor(() => h.CountOf<Microsoft.UI.Xaml.Shapes.Ellipse>() >= 2));
        h.Check("resizer handles materialized", await h.WaitFor(() => h.CountOf<Microsoft.UI.Xaml.Shapes.Rectangle>() >= 8));
    }
}

/// <summary>
/// Interaction: clicking a node selects it (OnNodeClick + OnSelectionChange), shift-clicking a
/// second node adds it to the selection, and clicking empty pane space clears the selection.
/// </summary>
internal sealed class NodeSelectionFixture : IFlowFixture
{
    public string Name => "Interaction_NodeSelection";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodesCompact(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe)));

        var labelA = await h.WaitForValue(() => h.FindText("Node A"));
        h.Check("node A label present", labelA is not null);
        if (labelA is null)
        {
            return;
        }

        h.Check("clicking node A fired OnNodeClick and selected it",
            await h.ClickElementUntilAsync(labelA, () => probe.LastNodeClickId == "a" && probe.LastSelection.Contains("a")));

        var labelB = await h.WaitForValue(() => h.FindText("Node B"));
        if (labelB is not null)
        {
            await h.ShiftClickElementAsync(labelB);
            h.Check("shift-clicking node B added it to the selection",
                await h.WaitFor(() => probe.LastSelection.Contains("a") && probe.LastSelection.Contains("b")));
        }

        // Click an empty region (top-right, clear of both nodes) to clear the selection.
        await h.ClickAtLocalAsync(h.Window.Content, 250, 30);
        h.Check("clicking empty pane cleared the selection",
            await h.WaitFor(() => probe.LastSelection.Count == 0));
    }
}

/// <summary>
/// Interaction: clicking an edge at its geometric midpoint fires OnEdgeClick and selects it.
/// </summary>
internal sealed class EdgeClickSelectFixture : IFlowFixture
{
    public string Name => "Interaction_EdgeClickSelect";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodesCompact(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe)));

        h.Check("surface rendered", await h.WaitFor(() => h.FindText("Node A") is not null && h.FindText("Node B") is not null));

        // Anchor world coordinates to node A's rendered Border (local origin == node A's world
        // origin at 40,40), so the click lands on the edge's 12px hit path regardless of any
        // pane/window offset. Node "a" out-port is world (180,65); node "b" in-port is (300,225).
        var borderA = h.FindNodeBorder("Node A");
        h.Check("node A border located", borderA is not null);
        if (borderA is null)
        {
            return;
        }

        Point mid = ReactorFlow.GetBezierPath(
            new Point(180, 65), ReactorFlowPosition.Right,
            new Point(300, 225), ReactorFlowPosition.Left).LabelPosition;

        // Click on the edge near its midpoint. The 12px hit path follows the curve, so sweep a few
        // points along the local tangent (the edge runs top-left -> bottom-right) until one lands on
        // the band — the exact parametric midpoint can sit in a thin sub-pixel seam.
        var onCurveOffsets = new (double Dx, double Dy)[] { (0, 0), (6, 6), (-6, -6), (10, 10), (-10, -10) };
        bool edgeClicked = false;
        foreach ((double dx, double dy) in onCurveOffsets)
        {
            await h.ClickAtLocalAsync(borderA, mid.X - 40 + dx, mid.Y - 40 + dy);
            if (await h.WaitFor(() => probe.EdgeClicks > 0 && probe.LastEdgeClickId == "e1", 4))
            {
                edgeClicked = true;
                break;
            }
        }

        h.Check("clicking the edge fired OnEdgeClick", edgeClicked);
    }
}

/// <summary>
/// Interaction: dragging from a source port to a target port creates a connection (OnConnect),
/// and the controlled surface folds it into a new edge.
/// </summary>
internal sealed class EdgeConnectFixture : IFlowFixture
{
    public string Name => "Interaction_EdgeConnect";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        // Two nodes, NO edge to start with; ports are connectable because EnableConnect wires OnConnect.
        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodesCompact(),
            Edges: Array.Empty<ReactorFlowEdge>(),
            Probe: probe,
            EnableConnect: true)));

        h.Check("surface rendered", await h.WaitFor(() => h.FindText("Node A") is not null && h.FindText("Node B") is not null));

        int edgesBefore = probe.Edges.Count;

        // Anchor world coordinates to node A's Border (local origin == world 40,40). Drag from a.out
        // (world 180,65) and release just LEFT of b.in (world 285,225) — over empty pane but within
        // the 24px connect threshold of the in-port at (300,225). Releasing over the pane (not over
        // node B) is what lets the pane's pointer-released handler resolve the nearest port.
        var borderA = h.FindNodeBorder("Node A");
        h.Check("node A border located", borderA is not null);
        if (borderA is null)
        {
            return;
        }

        h.Check("port-to-port drag fired OnConnect",
            await h.DragBetweenLocalUntilAsync(borderA, 180 - 40, 65 - 40, 285 - 40, 225 - 40,
                () => probe.ConnectCount > 0));
        h.Check("connection carried the right source/target",
            await h.WaitFor(() =>
                probe.LastConnection is { } c &&
                c.Source == "a" && c.SourcePort == "out" && c.Target == "b" && c.TargetPort == "in"));
        h.Check("connection added a new edge",
            await h.WaitFor(() => probe.Edges.Count > edgesBefore));
    }
}

/// <summary>
/// Interaction: selecting a node and pressing Delete removes it (and its connected edge) through
/// OnNodesChange / OnEdgesChange.
/// </summary>
internal sealed class EdgeDeleteFixture : IFlowFixture
{
    public string Name => "Interaction_DeleteSelection";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe)));

        var labelA = await h.WaitForValue(() => h.FindText("Node A"));
        h.Check("node A label present", labelA is not null);
        if (labelA is null)
        {
            return;
        }

        await h.ClickElementAsync(labelA);
        h.Check("node A selected before delete",
            await h.WaitFor(() => probe.LastSelection.Contains("a")));

        await h.PressDeleteAsync();

        h.Check("delete removed node A",
            await h.WaitFor(() => probe.Node("a") is null));
        h.Check("delete reported a node change for A",
            await h.WaitFor(() => probe.NodeChanges > 0 && probe.LastNodeChangeIds.Contains("a")));
        h.Check("delete removed the connected edge",
            await h.WaitFor(() => probe.Edges.All(e => e.Id != "e1")));
    }
}

/// <summary>
/// Interaction: with SelectionOnDrag enabled, rubber-banding over a node from empty pane space
/// selects it (OnSelectionChange).
/// </summary>
internal sealed class MarqueeSelectionFixture : IFlowFixture
{
    public string Name => "Interaction_MarqueeSelection";

    public async Task RunAsync(FlowTestHarness h)
    {
        var probe = new FlowProbe();

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: FlowScenes.TwoNodes(),
            Edges: FlowScenes.OneEdge(),
            Probe: probe,
            Options: new ReactorFlowOptions(SelectionOnDrag: true))));

        h.Check("surface rendered", await h.WaitFor(() => h.FindText("Node A") is not null));

        // Rubber-band from empty top-left (20,20) across node A (world 60..220, 60..120) but clear of
        // node B (world 520..680, 360..420).
        await h.DragBetweenLocalAsync(h.Window.Content, 20, 20, 300, 160);

        h.Check("marquee selected node A",
            await h.WaitFor(() => probe.SelectionChanges > 0 && probe.LastSelection.Contains("a")));
        h.Check("marquee did not select node B",
            await h.WaitFor(() => !probe.LastSelection.Contains("b")));
    }
}

/// <summary>
/// Interaction: dragging a node's bottom-right <see cref="ReactorFlow.NodeResizer"/> handle outward
/// grows the node — the resizer emits dimension changes through OnNodesChange, which the controlled
/// surface applies via <see cref="ReactorFlow.ApplyNodeChanges"/>.
/// </summary>
internal sealed class NodeResizerDragFixture : IFlowFixture
{
    public string Name => "Interaction_NodeResizerDrag";

    public async Task RunAsync(FlowTestHarness h)
    {
        const double startW = 160;
        const double startH = 80;

        var probe = new FlowProbe();
        var nodes = new List<ReactorFlowNode>
        {
            new("n", 60, 60, startW, startH, Type: "resizable", Data: "Resize me"),
        };

        var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
        {
            ["resizable"] = ctx => Canvas(
                    Border(TextBlock(ctx.Data?.ToString() ?? ctx.Id)
                            .Foreground(new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)))
                            .Margin(12, 8))
                        .Background(new SolidColorBrush(Color.FromArgb(255, 60, 64, 72)))
                        .CornerRadius(8)
                        .Width(ctx.Width)
                        .Height(ctx.Height),
                    ReactorFlow.NodeResizer(ctx, visibleWhenSelectedOnly: false))
                .Width(ctx.Width)
                .Height(ctx.Height),
        };

        await h.MountAsync(Component<ControlledFlow, ControlledFlowProps>(new ControlledFlowProps(
            InitialNodes: nodes,
            Edges: Array.Empty<ReactorFlowEdge>(),
            Probe: probe,
            NodeTypes: nodeTypes)));

        h.Check("resizable node rendered", await h.WaitFor(() => h.FindText("Resize me") is not null));

        // Anchor to the node body Border (local origin == node world origin 60,60). The bottom-right
        // resize handle sits at node-local (startW, startH); drag it outward by (+80,+80).
        var borderN = h.FindNodeBorder("Resize me");
        h.Check("node border located", borderN is not null);
        if (borderN is null)
        {
            return;
        }

        h.Check("dragging the resize handle grew the node",
            await h.DragBetweenLocalUntilAsync(borderN, startW, startH, startW + 80, startH + 80,
                () => probe.Node("n") is { } n && (n.Width > startW + 10 || n.Height > startH + 10)));
    }
}