using Reactor.Community.ReactorFlow;
using Windows.Foundation;
using Xunit;

namespace Reactor.Community.ReactorFlow.Tests;

// Tier-1 coverage for the wheel-zoom anchor transform behind the surface's ZoomOnScroll /
// ZoomStep / MinZoom / MaxZoom options: zooming about the pointer must keep the world point
// under the cursor fixed and clamp to the configured limits.
public class WheelZoomAnchorTests
{
    [Fact]
    public void ZoomAround_KeepsWorldPointUnderCursorFixed()
    {
        var viewport = new ReactorFlowViewport(0, 0, 1);

        ReactorFlowViewport zoomed = ReactorFlow.ZoomAround(viewport, factor: 2, px: 100, py: 50, minZoom: 0.1, maxZoom: 4);

        Assert.Equal(2, zoomed.Zoom, precision: 6);

        // World point under the cursor is unchanged by the zoom: (p - vp) / zoom.
        double worldBeforeX = (100 - viewport.X) / viewport.Zoom;
        double worldBeforeY = (50 - viewport.Y) / viewport.Zoom;
        double worldAfterX = (100 - zoomed.X) / zoomed.Zoom;
        double worldAfterY = (50 - zoomed.Y) / zoomed.Zoom;

        Assert.Equal(worldBeforeX, worldAfterX, precision: 6);
        Assert.Equal(worldBeforeY, worldAfterY, precision: 6);
    }

    [Fact]
    public void ZoomAround_ClampsToMaxZoom()
    {
        var viewport = new ReactorFlowViewport(120, 90, 1.5);

        ReactorFlowViewport zoomed = ReactorFlow.ZoomAround(viewport, factor: 100, px: 400, py: 300, minZoom: 0.3, maxZoom: 2);

        Assert.Equal(2, zoomed.Zoom, precision: 6);
    }

    [Fact]
    public void ZoomAround_ClampsToMinZoom()
    {
        var viewport = new ReactorFlowViewport(120, 90, 0.5);

        ReactorFlowViewport zoomed = ReactorFlow.ZoomAround(viewport, factor: 0.001, px: 400, py: 300, minZoom: 0.3, maxZoom: 2);

        Assert.Equal(0.3, zoomed.Zoom, precision: 6);
    }

    [Fact]
    public void ZoomAround_ClampedZoom_StillAnchorsAtCursor()
    {
        var viewport = new ReactorFlowViewport(-30, 45, 1.8);

        ReactorFlowViewport zoomed = ReactorFlow.ZoomAround(viewport, factor: 100, px: 250, py: 175, minZoom: 0.3, maxZoom: 2);

        Assert.Equal(2, zoomed.Zoom, precision: 6);
        double worldBefore = (250 - viewport.X) / viewport.Zoom;
        double worldAfter = (250 - zoomed.X) / zoomed.Zoom;
        Assert.Equal(worldBefore, worldAfter, precision: 6);
    }
}

// Tier-1 coverage for the alignment-guide snapping behind the ShowAlignmentGuides /
// AlignmentThreshold options: a dragged node snaps its left/center/right (and top/center/bottom)
// to a nearby peer within the threshold and emits a guide line, and leaves the position alone
// otherwise.
public class AlignSnapTests
{
    private static ReactorFlowNode Dragged() => new("drag", 0, 0, 100, 40);

    private static IReadOnlyDictionary<string, ReactorFlow.FlowBox> Boxes(double worldX, double worldY)
        => new Dictionary<string, ReactorFlow.FlowBox>
        {
            ["static"] = new ReactorFlow.FlowBox(new ReactorFlowNode("static", 0, 0, 100, 40), worldX, worldY),
        };

    [Fact]
    public void SnapsLeftEdgeToPeerAndEmitsVerticalGuide()
    {
        (double nx, double ny, IReadOnlyList<ReactorFlow.AlignGuide> guides) =
            ReactorFlow.AlignSnap(Dragged(), relX: 203, relY: 0, parentOffX: 0, parentOffY: 0, Boxes(200, 300), threshold: 6);

        Assert.Equal(200, nx, precision: 6);
        Assert.Equal(0, ny, precision: 6);

        ReactorFlow.AlignGuide guide = Assert.Single(guides);
        Assert.True(guide.Vertical);
        Assert.Equal(200, guide.Pos, precision: 6);
    }

    [Fact]
    public void SnapsTopEdgeToPeerAndEmitsHorizontalGuide()
    {
        (double nx, double ny, IReadOnlyList<ReactorFlow.AlignGuide> guides) =
            ReactorFlow.AlignSnap(Dragged(), relX: 0, relY: 303, parentOffX: 0, parentOffY: 0, Boxes(500, 300), threshold: 6);

        Assert.Equal(300, ny, precision: 6);

        ReactorFlow.AlignGuide guide = Assert.Single(guides);
        Assert.False(guide.Vertical);
        Assert.Equal(300, guide.Pos, precision: 6);
    }

    [Fact]
    public void BeyondThreshold_LeavesPositionUnchangedWithNoGuides()
    {
        (double nx, double ny, IReadOnlyList<ReactorFlow.AlignGuide> guides) =
            ReactorFlow.AlignSnap(Dragged(), relX: 210, relY: 0, parentOffX: 0, parentOffY: 0, Boxes(200, 300), threshold: 6);

        Assert.Equal(210, nx, precision: 6);
        Assert.Equal(0, ny, precision: 6);
        Assert.Empty(guides);
    }

    [Fact]
    public void ThresholdIsStrict_ExactBoundaryDoesNotSnap()
    {
        (double nx, _, IReadOnlyList<ReactorFlow.AlignGuide> guides) =
            ReactorFlow.AlignSnap(Dragged(), relX: 206, relY: 0, parentOffX: 0, parentOffY: 0, Boxes(200, 300), threshold: 6);

        Assert.Equal(206, nx, precision: 6);
        Assert.Empty(guides);
    }
}
