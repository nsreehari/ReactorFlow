using Reactor.Community.ReactorFlow;
using Windows.Foundation;
using Xunit;

namespace Reactor.Community.ReactorFlow.Tests;

public class ApplyNodeChangesTests
{
    private static IReadOnlyList<ReactorFlowNode> Nodes() => new List<ReactorFlowNode>
    {
        new("a", 0, 0, 100, 50),
        new("b", 200, 100, 120, 60),
        new("c", 400, 200, 80, 40),
    };

    [Fact]
    public void PositionChange_UpdatesCoordinates()
    {
        var result = ReactorFlow.ApplyNodeChanges(
            new[] { new ReactorFlowNodePositionChange("b", 320, 340) },
            Nodes());

        ReactorFlowNode b = result.Single(n => n.Id == "b");
        Assert.Equal(320, b.X);
        Assert.Equal(340, b.Y);
    }

    [Fact]
    public void DimensionsChange_UpdatesSize()
    {
        var result = ReactorFlow.ApplyNodeChanges(
            new[] { new ReactorFlowNodeDimensionsChange("a", 150, 90) },
            Nodes());

        ReactorFlowNode a = result.Single(n => n.Id == "a");
        Assert.Equal(150, a.Width);
        Assert.Equal(90, a.Height);
    }

    [Fact]
    public void RemoveChange_DropsNode()
    {
        var result = ReactorFlow.ApplyNodeChanges(
            new[] { new ReactorFlowNodeRemoveChange("b") },
            Nodes());

        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, n => n.Id == "b");
    }

    [Fact]
    public void SelectChange_IsIgnored()
    {
        var original = Nodes();
        var result = ReactorFlow.ApplyNodeChanges(
            new[] { new ReactorFlowNodeSelectChange("a", true) },
            original);

        Assert.Equal(original.Count, result.Count);
        Assert.Equal(original.Select(n => n.Id), result.Select(n => n.Id));
    }

    [Fact]
    public void PreservesOriginalOrder()
    {
        var result = ReactorFlow.ApplyNodeChanges(
            new[] { new ReactorFlowNodePositionChange("c", 10, 10) },
            Nodes());

        Assert.Equal(new[] { "a", "b", "c" }, result.Select(n => n.Id));
    }

    [Fact]
    public void UnknownId_IsNoOp()
    {
        var original = Nodes();
        var result = ReactorFlow.ApplyNodeChanges(
            new[] { new ReactorFlowNodePositionChange("zzz", 1, 1) },
            original);

        Assert.Equal(original.Select(n => (n.Id, n.X, n.Y)), result.Select(n => (n.Id, n.X, n.Y)));
    }
}

public class ApplyEdgeChangesTests
{
    private static IReadOnlyList<ReactorFlowEdge> Edges() => new List<ReactorFlowEdge>
    {
        new("e1", "a", "b"),
        new("e2", "b", "c"),
    };

    [Fact]
    public void RemoveChange_DropsEdge()
    {
        var result = ReactorFlow.ApplyEdgeChanges(
            new[] { new ReactorFlowEdgeRemoveChange("e1") },
            Edges());

        Assert.Single(result);
        Assert.Equal("e2", result[0].Id);
    }

    [Fact]
    public void NoRemoval_ReturnsSameInstance()
    {
        var original = Edges();
        var result = ReactorFlow.ApplyEdgeChanges(
            new[] { new ReactorFlowEdgeSelectChange("e1", true) },
            original);

        Assert.Same(original, result);
    }
}

public class GetConnectedEdgesTests
{
    private static IReadOnlyList<ReactorFlowEdge> Edges() => new List<ReactorFlowEdge>
    {
        new("e1", "a", "b"),
        new("e2", "b", "c"),
        new("e3", "c", "a"),
        new("e4", "c", "d"),
    };

    [Fact]
    public void ReturnsEdgesWhereNodeIsSourceOrTarget()
    {
        var result = ReactorFlow.GetConnectedEdges("a", Edges());

        Assert.Equal(new[] { "e1", "e3" }, result.Select(e => e.Id).OrderBy(id => id));
    }

    [Fact]
    public void UnconnectedNode_ReturnsEmpty()
    {
        var result = ReactorFlow.GetConnectedEdges("zzz", Edges());

        Assert.Empty(result);
    }

    [Fact]
    public void RemovingNode_CascadesToConnectedEdges()
    {
        var edges = Edges();

        // Simulate the surface's delete cascade: drop the node's edges via ApplyEdgeChanges.
        var removals = ReactorFlow.GetConnectedEdges("c", edges)
            .Select(e => new ReactorFlowEdgeRemoveChange(e.Id))
            .ToArray();
        var remaining = ReactorFlow.ApplyEdgeChanges(removals, edges);

        Assert.Equal(new[] { "e1" }, remaining.Select(e => e.Id));
    }
}

public class FitViewTests
{
    [Fact]
    public void EmptyNodes_ReturnsDefaultViewport()
    {
        var result = ReactorFlow.FitView(Array.Empty<ReactorFlowNode>(), new Size(800, 600));

        Assert.Equal(0, result.X);
        Assert.Equal(0, result.Y);
        Assert.Equal(1, result.Zoom);
    }

    [Fact]
    public void ZeroPane_ReturnsDefaultViewport()
    {
        var nodes = new[] { new ReactorFlowNode("a", 0, 0, 100, 50) };
        var result = ReactorFlow.FitView(nodes, new Size(0, 0));

        Assert.Equal(1, result.Zoom);
    }

    [Fact]
    public void CentersContentInPane()
    {
        var nodes = new[]
        {
            new ReactorFlowNode("a", 100, 100, 100, 100),
            new ReactorFlowNode("b", 300, 300, 100, 100),
        };
        var pane = new Size(800, 600);
        var vp = ReactorFlow.FitView(nodes, pane, padding: 40);

        // Content bounds: x [100,400], y [100,400] -> center world (250, 250).
        double screenCenterX = (250 * vp.Zoom) + vp.X;
        double screenCenterY = (250 * vp.Zoom) + vp.Y;

        Assert.Equal(pane.Width / 2, screenCenterX, precision: 6);
        Assert.Equal(pane.Height / 2, screenCenterY, precision: 6);
    }

    [Fact]
    public void ClampsToMaxZoom_ForTinyContent()
    {
        var nodes = new[] { new ReactorFlowNode("a", 0, 0, 10, 10) };
        var vp = ReactorFlow.FitView(nodes, new Size(800, 600), padding: 40, minZoom: 0.1, maxZoom: 2.0);

        Assert.Equal(2.0, vp.Zoom, precision: 6);
    }

    [Fact]
    public void ClampsToMinZoom_ForHugeContent()
    {
        var nodes = new[]
        {
            new ReactorFlowNode("a", 0, 0, 100, 100),
            new ReactorFlowNode("b", 10000, 10000, 100, 100),
        };
        var vp = ReactorFlow.FitView(nodes, new Size(800, 600), padding: 40, minZoom: 0.25, maxZoom: 2.0);

        Assert.Equal(0.25, vp.Zoom, precision: 6);
    }
}

/// <summary>
/// FocusNode (the ambient context command backed by the surface) frames exactly one node
/// using the shared fit-view math: <c>FitView(new[] { targetBox }, paneSize, 40, minZoom, maxZoom)</c>
/// over the already-resolved effective node box. These tests pin that single-node framing contract.
/// </summary>
public class FocusNodeFramingTests
{
    [Fact]
    public void FocusSingleNode_CentersThatNode()
    {
        var target = new ReactorFlowNode("b", 600, 400, 160, 60);
        var pane = new Size(800, 600);
        var vp = ReactorFlow.FitView(new[] { target }, pane, padding: 40);

        double centerX = target.X + (target.Width / 2);
        double centerY = target.Y + (target.Height / 2);
        double screenX = (centerX * vp.Zoom) + vp.X;
        double screenY = (centerY * vp.Zoom) + vp.Y;

        Assert.Equal(pane.Width / 2, screenX, precision: 6);
        Assert.Equal(pane.Height / 2, screenY, precision: 6);
    }

    [Fact]
    public void FocusSingleNode_IgnoresOtherNodes()
    {
        var a = new ReactorFlowNode("a", 0, 0, 100, 60);
        var b = new ReactorFlowNode("b", 900, 700, 160, 60);
        var pane = new Size(800, 600);

        var focusB = ReactorFlow.FitView(new[] { b }, pane, padding: 40);
        var fitBoth = ReactorFlow.FitView(new[] { a, b }, pane, padding: 40);

        double bx = b.X + (b.Width / 2);
        double focusScreenX = (bx * focusB.Zoom) + focusB.X;
        double bothScreenX = (bx * fitBoth.Zoom) + fitBoth.X;

        // Framing only b puts b at the pane center; fitting both does not (a pulls the framing off b).
        Assert.Equal(pane.Width / 2, focusScreenX, precision: 6);
        Assert.NotEqual(pane.Width / 2, bothScreenX, precision: 3);
    }

    [Fact]
    public void FocusSingleNode_ClampsToMaxZoom()
    {
        var target = new ReactorFlowNode("b", 600, 400, 160, 60);
        var vp = ReactorFlow.FitView(new[] { target }, new Size(800, 600), padding: 40, minZoom: 0.3, maxZoom: 2.0);

        Assert.Equal(2.0, vp.Zoom, precision: 6);
    }
}

public class SnapTests
{
    [Theory]
    [InlineData(0, 15, 0)]
    [InlineData(7, 15, 0)]
    [InlineData(8, 15, 15)]
    [InlineData(22, 15, 15)]
    [InlineData(23, 15, 30)]
    [InlineData(-7, 15, 0)]
    [InlineData(-8, 15, -15)]
    public void SnapsToNearestMultiple(double value, double grid, double expected)
    {
        Assert.Equal(expected, ReactorFlow.Snap(value, grid), precision: 6);
    }

    [Fact]
    public void NonPositiveGrid_ReturnsValueUnchanged()
    {
        Assert.Equal(42.5, ReactorFlow.Snap(42.5, 0), precision: 6);
        Assert.Equal(42.5, ReactorFlow.Snap(42.5, -5), precision: 6);
    }
}

public class GetVisibleNodesTests
{
    private static IReadOnlyList<ReactorFlowNode> Nodes() => new List<ReactorFlowNode>
    {
        new("onscreen", 0, 0, 100, 50),
        new("offscreen", 5000, 5000, 100, 50),
    };

    [Fact]
    public void CullsNodesOutsideViewport()
    {
        var visible = ReactorFlow.GetVisibleNodes(
            Nodes(),
            new ReactorFlowViewport(0, 0, 1),
            new Size(800, 600));

        Assert.Equal(new[] { "onscreen" }, visible.Select(n => n.Id));
    }

    [Fact]
    public void MarginExpandsVisibleRegion()
    {
        var nodes = new[] { new ReactorFlowNode("just-out", 820, 0, 100, 50) };

        var withoutMargin = ReactorFlow.GetVisibleNodes(nodes, new ReactorFlowViewport(0, 0, 1), new Size(800, 600));
        var withMargin = ReactorFlow.GetVisibleNodes(nodes, new ReactorFlowViewport(0, 0, 1), new Size(800, 600), margin: 200);

        Assert.Empty(withoutMargin);
        Assert.Single(withMargin);
    }

    [Fact]
    public void ZeroPane_ReturnsAllNodes()
    {
        var nodes = Nodes();
        var visible = ReactorFlow.GetVisibleNodes(nodes, new ReactorFlowViewport(), new Size(0, 0));

        Assert.Equal(nodes.Count, visible.Count);
    }
}

public class GetAbsolutePositionTests
{
    private static IReadOnlyList<ReactorFlowNode> Nodes() => new List<ReactorFlowNode>
    {
        new("group", 100, 100, 400, 300),
        new("child", 20, 30, 80, 40, ParentId: "group"),
        new("grandchild", 5, 5, 20, 20, ParentId: "child"),
        new("free", 700, 700, 50, 50),
    };

    [Fact]
    public void ChildPositionIsRelativeToParent()
    {
        var (x, y) = ReactorFlow.GetAbsolutePosition("child", Nodes());

        Assert.Equal(120, x, precision: 6);
        Assert.Equal(130, y, precision: 6);
    }

    [Fact]
    public void NestedChild_SumsWholeParentChain()
    {
        var (x, y) = ReactorFlow.GetAbsolutePosition("grandchild", Nodes());

        Assert.Equal(125, x, precision: 6);
        Assert.Equal(135, y, precision: 6);
    }

    [Fact]
    public void RootNode_ReturnsOwnPosition()
    {
        var (x, y) = ReactorFlow.GetAbsolutePosition("free", Nodes());

        Assert.Equal(700, x, precision: 6);
        Assert.Equal(700, y, precision: 6);
    }
}

public class CoordinateTransformTests
{
    [Fact]
    public void ScreenToFlow_InvertsViewportPanAndZoom()
    {
        var viewport = new ReactorFlowViewport(100, 40, 2);
        Point flow = ReactorFlow.ScreenToFlowPosition(new Point(300, 240), viewport);

        Assert.Equal(100, flow.X, precision: 6);
        Assert.Equal(100, flow.Y, precision: 6);
    }

    [Fact]
    public void FlowToScreen_AppliesViewportPanAndZoom()
    {
        var viewport = new ReactorFlowViewport(100, 40, 2);
        Point screen = ReactorFlow.FlowToScreenPosition(new Point(100, 100), viewport);

        Assert.Equal(300, screen.X, precision: 6);
        Assert.Equal(240, screen.Y, precision: 6);
    }

    [Fact]
    public void ScreenToFlow_And_FlowToScreen_RoundTrip()
    {
        var viewport = new ReactorFlowViewport(-73, 12.5, 1.6);
        var original = new Point(214, 389);

        Point roundTrip = ReactorFlow.FlowToScreenPosition(
            ReactorFlow.ScreenToFlowPosition(original, viewport), viewport);

        Assert.Equal(original.X, roundTrip.X, precision: 6);
        Assert.Equal(original.Y, roundTrip.Y, precision: 6);
    }

    [Fact]
    public void ScreenToFlow_TreatsNonPositiveZoomAsOne()
    {
        var viewport = new ReactorFlowViewport(10, 20, 0);
        Point flow = ReactorFlow.ScreenToFlowPosition(new Point(50, 60), viewport);

        Assert.Equal(40, flow.X, precision: 6);
        Assert.Equal(40, flow.Y, precision: 6);
    }
}

public class ReconnectEdgeTests
{
    private static IReadOnlyList<ReactorFlowEdge> Edges() => new List<ReactorFlowEdge>
    {
        new("e1", "a", "b", "out", "in"),
        new("e2", "b", "c", "out", "in"),
    };

    [Fact]
    public void ReplacesEndpointsOfMatchingEdge()
    {
        var result = ReactorFlow.ReconnectEdge(
            "e1",
            new ReactorFlowConnection("a", "out", "c", "in"),
            Edges());

        ReactorFlowEdge e1 = result.Single(e => e.Id == "e1");
        Assert.Equal("a", e1.Source);
        Assert.Equal("out", e1.SourcePort);
        Assert.Equal("c", e1.Target);
        Assert.Equal("in", e1.TargetPort);
    }

    [Fact]
    public void LeavesOtherEdgesUntouched()
    {
        var original = Edges();
        var result = ReactorFlow.ReconnectEdge(
            "e1",
            new ReactorFlowConnection("a", "out", "c", "in"),
            original);

        ReactorFlowEdge e2 = result.Single(e => e.Id == "e2");
        Assert.Equal(original.Single(e => e.Id == "e2"), e2);
    }

    [Fact]
    public void UnknownEdgeId_ReturnsListUnchanged()
    {
        var original = Edges();
        var result = ReactorFlow.ReconnectEdge(
            "missing",
            new ReactorFlowConnection("a", "out", "c", "in"),
            original);

        Assert.Equal(original, result);
    }
}

public class DeriveEdgesTests
{
    [Fact]
    public void BuildsEdgeFromPortLink()
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("a", 0, 0, 100, 50, Ports: new List<ReactorFlowPort>
            {
                new("out", ReactorFlowPosition.Right, Links: new List<ReactorFlowPortLink>
                {
                    new("b", "in", Label: "flow", Animated: true),
                }),
            }),
            new("b", 200, 0, 100, 50, Ports: new List<ReactorFlowPort>
            {
                new("in", ReactorFlowPosition.Left),
            }),
        };

        var edges = ReactorFlow.DeriveEdges(nodes);

        ReactorFlowEdge edge = Assert.Single(edges);
        Assert.Equal("a:out->b:in", edge.Id);
        Assert.Equal("a", edge.Source);
        Assert.Equal("out", edge.SourcePort);
        Assert.Equal("b", edge.Target);
        Assert.Equal("in", edge.TargetPort);
        Assert.Equal("flow", edge.Label);
        Assert.True(edge.Animated);
    }

    [Fact]
    public void MultipleLinksAndPortsAllContribute()
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("a", 0, 0, 100, 50, Ports: new List<ReactorFlowPort>
            {
                new("o1", ReactorFlowPosition.Right, Links: new List<ReactorFlowPortLink>
                {
                    new("b", "in"),
                    new("c", "in"),
                }),
                new("o2", ReactorFlowPosition.Bottom, Links: new List<ReactorFlowPortLink>
                {
                    new("c", "in2"),
                }),
            }),
        };

        var edges = ReactorFlow.DeriveEdges(nodes);

        Assert.Equal(3, edges.Count);
        Assert.Contains(edges, e => e.Id == "a:o1->b:in");
        Assert.Contains(edges, e => e.Id == "a:o1->c:in");
        Assert.Contains(edges, e => e.Id == "a:o2->c:in2");
    }

    [Fact]
    public void NodesWithoutPortsOrLinksContributeNothing()
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("a", 0, 0, 100, 50),
            new("b", 200, 0, 100, 50, Ports: new List<ReactorFlowPort>
            {
                new("in", ReactorFlowPosition.Left),
            }),
        };

        Assert.Empty(ReactorFlow.DeriveEdges(nodes));
    }
}

public class PortLocalPointTests
{
    private static readonly ReactorFlowNode Node = new("n", 10, 20, 100, 40);

    [Fact]
    public void CenteredPortsSitAtSideMidpoints()
    {
        Assert.Equal((50d, 0d), ReactorFlow.PortLocalPoint(Node, new("t", ReactorFlowPosition.Top)));
        Assert.Equal((50d, 40d), ReactorFlow.PortLocalPoint(Node, new("b", ReactorFlowPosition.Bottom)));
        Assert.Equal((0d, 20d), ReactorFlow.PortLocalPoint(Node, new("l", ReactorFlowPosition.Left)));
        Assert.Equal((100d, 20d), ReactorFlow.PortLocalPoint(Node, new("r", ReactorFlowPosition.Right)));
    }

    [Fact]
    public void AlignmentMovesAnchorAlongTheSide()
    {
        // Custom port content is centered on exactly this anchor, so the chip center and the
        // edge endpoint always coincide for any side/alignment.
        Assert.Equal((25d, 0d), ReactorFlow.PortLocalPoint(Node, new("t", ReactorFlowPosition.Top, Alignment: 0.25)));
        Assert.Equal((100d, 30d), ReactorFlow.PortLocalPoint(Node, new("r", ReactorFlowPosition.Right, Alignment: 0.75)));
        Assert.Equal((0d, 40d), ReactorFlow.PortLocalPoint(Node, new("l", ReactorFlowPosition.Left, Alignment: 1.0)));
    }
}

public class MiniMapProjectionTests
{
    [Fact]
    public void EmptyGraphUsesSeededBounds()
    {
        MiniMapProjection.Frame frame = MiniMapProjection.Compute(new List<ReactorFlowNode>(), 200);

        // Seeded content window is (0,0)-(400,300): the frame keeps a stable aspect and scale.
        Assert.Equal(200, frame.FrameW);
        Assert.True(frame.FrameH is >= 90 and <= 160);
        Assert.True(frame.Scale > 0);
    }

    [Fact]
    public void WorldToMiniAndBackRoundTrips()
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("a", -100, -50, 120, 60),
            new("b", 500, 400, 120, 60),
        };
        MiniMapProjection.Frame frame = MiniMapProjection.Compute(nodes, 220);

        (double mx, double my) = MiniMapProjection.WorldToMini(frame, 300, 220);
        (double wx, double wy) = MiniMapProjection.MiniToWorld(frame, mx, my);

        Assert.Equal(300, wx, 6);
        Assert.Equal(220, wy, 6);
    }

    [Fact]
    public void HiddenNodesDoNotExpandBounds()
    {
        var withHidden = new List<ReactorFlowNode>
        {
            new("a", 0, 0, 100, 50),
            new("b", 5000, 5000, 100, 50, Hidden: true),
        };
        var withoutHidden = new List<ReactorFlowNode> { new("a", 0, 0, 100, 50) };

        MiniMapProjection.Frame a = MiniMapProjection.Compute(withHidden, 200);
        MiniMapProjection.Frame b = MiniMapProjection.Compute(withoutHidden, 200);

        Assert.Equal(b.Scale, a.Scale, 9);
        Assert.Equal(b.FrameH, a.FrameH, 9);
    }

    [Fact]
    public void CenterOnPlacesWorldPointAtPaneCenter()
    {
        var vp = new ReactorFlowViewport(0, 0, 2);
        var pane = new Size(800, 600);

        ReactorFlowViewport next = MiniMapProjection.CenterOn(vp, pane, 100, 50);

        // Screen position of the world point must land on the pane center.
        Assert.Equal(400, (100 * next.Zoom) + next.X, 6);
        Assert.Equal(300, (50 * next.Zoom) + next.Y, 6);
        Assert.Equal(2, next.Zoom);
    }

    [Fact]
    public void ZoomClampsAndKeepsPaneCenterStable()
    {
        var vp = new ReactorFlowViewport(120, 90, 1);
        var pane = new Size(800, 600);

        ReactorFlowViewport zoomed = MiniMapProjection.Zoom(vp, pane, 1.15, 0.3, 2.0);

        Assert.Equal(1.15, zoomed.Zoom, 6);
        // The world point under the pane center is unchanged by the zoom.
        double worldBeforeX = (400 - vp.X) / vp.Zoom;
        double worldAfterX = (400 - zoomed.X) / zoomed.Zoom;
        Assert.Equal(worldBeforeX, worldAfterX, 6);

        ReactorFlowViewport clamped = MiniMapProjection.Zoom(vp, pane, 100, 0.3, 2.0);
        Assert.Equal(2.0, clamped.Zoom, 6);
    }

    [Fact]
    public void DragToMovesNodeByScaledMiniDelta()
    {
        MiniMapProjection.Frame frame = MiniMapProjection.Compute(
            new List<ReactorFlowNode> { new("a", 0, 0, 100, 50) }, 200);

        (double x, double y) = MiniMapProjection.DragTo(10, 20, (5, 5), (5 + frame.Scale * 30, 5 + frame.Scale * 40), frame.Scale);

        Assert.Equal(40, x, 6);
        Assert.Equal(60, y, 6);
    }
}

public class IntersectionTests
{
    private static IReadOnlyList<ReactorFlowNode> Nodes() => new List<ReactorFlowNode>
    {
        new("a", 0, 0, 100, 100),
        new("b", 50, 50, 100, 100),    // partially overlaps a
        new("inside", 10, 10, 20, 20), // fully inside a
        new("far", 400, 400, 30, 30),  // no overlap
    };

    [Fact]
    public void GetIntersecting_Partial_ReturnsAllOverlaps()
    {
        var hits = ReactorFlow.GetIntersectingNodes(Nodes()[0], Nodes());

        Assert.Equal(2, hits.Count);
        Assert.Contains(hits, n => n.Id == "b");
        Assert.Contains(hits, n => n.Id == "inside");
        Assert.DoesNotContain(hits, n => n.Id == "far");
    }

    [Fact]
    public void GetIntersecting_FullContainment_ReturnsOnlyContained()
    {
        var hits = ReactorFlow.GetIntersectingNodes(Nodes()[0], Nodes(), partially: false);

        ReactorFlowNode only = Assert.Single(hits);
        Assert.Equal("inside", only.Id);
    }

    [Fact]
    public void GetIntersecting_ExcludesSelfAndHidden()
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("a", 0, 0, 100, 100),
            new("hidden", 10, 10, 20, 20, Hidden: true),
        };

        Assert.Empty(ReactorFlow.GetIntersectingNodes(nodes[0], nodes));
    }

    [Fact]
    public void GetIntersecting_FlattensSubflowToWorldSpace()
    {
        var nodes = new List<ReactorFlowNode>
        {
            new("group", 200, 200, 400, 400),
            new("child", 10, 10, 40, 40, ParentId: "group"), // absolute (210, 210)
            new("probe", 215, 215, 10, 10),                  // overlaps child's world rect
        };

        var hits = ReactorFlow.GetIntersectingNodes(nodes[1], nodes);

        Assert.Contains(hits, n => n.Id == "probe");
    }

    [Fact]
    public void IsNodeIntersecting_ChecksNodeAgainstArea()
    {
        var nodes = Nodes();

        Assert.True(ReactorFlow.IsNodeIntersecting(nodes[2], new Rect(0, 0, 100, 100), nodes));
        Assert.True(ReactorFlow.IsNodeIntersecting(nodes[2], new Rect(0, 0, 100, 100), nodes, partially: false));
        Assert.False(ReactorFlow.IsNodeIntersecting(nodes[1], new Rect(0, 0, 60, 60), nodes, partially: false));
    }
}

public class PersistedFlowLayoutSerializationTests
{
    [Fact]
    public void RoundTripsPositionsSizeAndViewport()
    {
        var nodes = new Dictionary<string, ReactorFlowHooks.FlowNodeGeom>
        {
            ["a"] = new(10, 20, 100, 50),
            ["b"] = new(-5.5, 33.25, 120, 60),
        };
        var state = new ReactorFlowHooks.LayoutState(nodes, new ReactorFlowViewport(7, -8, 1.5));

        string blob = ReactorFlowHooks.SerializeLayout(state);
        ReactorFlowHooks.LayoutState back = ReactorFlowHooks.ParseLayout(blob);

        Assert.Equal(7, back.Viewport.X);
        Assert.Equal(-8, back.Viewport.Y);
        Assert.Equal(1.5, back.Viewport.Zoom);
        Assert.Equal(new ReactorFlowHooks.FlowNodeGeom(10, 20, 100, 50), back.Nodes["a"]);
        Assert.Equal(new ReactorFlowHooks.FlowNodeGeom(-5.5, 33.25, 120, 60), back.Nodes["b"]);
    }

    [Fact]
    public void NullOrMalformedBlob_YieldsEmptyLayoutWithIdentityViewport()
    {
        foreach (string? blob in new[] { null, "", "   ", "not json", "[]" })
        {
            ReactorFlowHooks.LayoutState state = ReactorFlowHooks.ParseLayout(blob);
            Assert.Empty(state.Nodes);
            Assert.Equal(0, state.Viewport.X);
            Assert.Equal(0, state.Viewport.Y);
            Assert.Equal(1, state.Viewport.Zoom);
        }
    }

    [Fact]
    public void SerializationIsDeterministicRegardlessOfInsertionOrder()
    {
        var forward = new Dictionary<string, ReactorFlowHooks.FlowNodeGeom>
        {
            ["a"] = new(1, 1, 10, 10),
            ["b"] = new(2, 2, 20, 20),
        };
        var reverse = new Dictionary<string, ReactorFlowHooks.FlowNodeGeom>
        {
            ["b"] = new(2, 2, 20, 20),
            ["a"] = new(1, 1, 10, 10),
        };
        var vp = new ReactorFlowViewport(0, 0, 1);

        Assert.Equal(
            ReactorFlowHooks.SerializeLayout(new ReactorFlowHooks.LayoutState(forward, vp)),
            ReactorFlowHooks.SerializeLayout(new ReactorFlowHooks.LayoutState(reverse, vp)));
    }
}

