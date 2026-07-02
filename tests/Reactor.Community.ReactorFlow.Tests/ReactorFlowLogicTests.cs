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
