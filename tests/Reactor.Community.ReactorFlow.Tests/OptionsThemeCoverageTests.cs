using Reactor.Community.ReactorFlow;
using Xunit;

namespace Reactor.Community.ReactorFlow.Tests;

// Locks the public default contract for every ReactorFlowOptions knob. Each prop is asserted
// here so a silent default change is caught; the trailing comment maps each prop to the test (or
// live UI fixture) that validates its behavior, so "every prop is covered" is auditable.
public class ReactorFlowOptionsDefaultsTests
{
    [Fact]
    public void Defaults_MatchThePublishedContract()
    {
        var o = new ReactorFlowOptions();

        Assert.Equal(0.3, o.MinZoom, precision: 6);              // WheelZoomAnchorTests / FitViewTests clamp
        Assert.Equal(2.0, o.MaxZoom, precision: 6);              // WheelZoomAnchorTests / FitViewTests clamp
        Assert.True(o.PanOnDrag);                                 // Tier-2 interaction (pointer pan)
        Assert.True(o.ZoomOnScroll);                             // WheelZoomAnchorTests (anchor math) + Tier-2 wheel
        Assert.True(o.ShowPortHandles);                          // Tier-2 display (handle dots)
        Assert.True(o.ShowEdgeLabels);                           // Tier-2 display (edge labels)
        Assert.Equal(10, o.PortHandleSize, precision: 6);        // Tier-2 display
        Assert.Equal(12, o.NodeCornerRadius, precision: 6);      // Tier-2 display
        Assert.Equal(1.15, o.ZoomStep, precision: 6);            // WheelZoomAnchorTests (factor) + Tier-2 wheel
        Assert.Equal(24, o.ConnectThreshold, precision: 6);      // Tier-2 interaction (connect hit radius)
        Assert.True(o.NodesDraggable);                           // Tier-2 interaction (drag) + ApplyNodeChangesTests
        Assert.True(o.NodesSelectable);                          // Tier-2 interaction (select)
        Assert.True(o.EdgesSelectable);                          // Tier-2 interaction (select)
        Assert.True(o.ElementsDeletable);                        // ApplyNodeChangesTests / ApplyEdgeChangesTests (Remove)
        Assert.False(o.FitViewOnInit);                           // FitViewTests (FitView math) + Tier-2 init
        Assert.False(o.SnapToGrid);                              // SnapTests
        Assert.Equal(15, o.SnapGridSize, precision: 6);          // SnapTests (grid=15 theory)
        Assert.False(o.ShowAlignmentGuides);                     // AlignSnapTests
        Assert.Equal(6, o.AlignmentThreshold, precision: 6);     // AlignSnapTests (threshold=6)
        Assert.False(o.OnlyRenderVisibleElements);               // GetVisibleNodesTests
        Assert.Equal(200, o.VirtualizationMargin, precision: 6); // GetVisibleNodesTests (margin)
        Assert.False(o.SelectionOnDrag);                         // Tier-2 interaction (marquee) + IntersectionTests
        Assert.True(o.EdgesReconnectable);                       // ReconnectEdgeTests + Tier-2 interaction
        Assert.Equal(ReactorFlowColorMode.System, o.ColorMode);  // Tier-2 (ThemeRef palette needs the XAML runtime)
    }
}

public class ReactorFlowMiniMapOptionsDefaultsTests
{
    [Fact]
    public void EveryInteractiveKnobIsOffByDefault()
    {
        var o = new ReactorFlowMiniMapOptions();

        Assert.Equal(ReactorFlowCorner.BottomRight, o.Corner);
        Assert.Equal(200, o.Width, precision: 6);
        Assert.Equal(16, o.Margin, precision: 6);
        Assert.False(o.Pannable);
        Assert.False(o.Zoomable);
        Assert.False(o.NodesDraggable);
        Assert.Null(o.NodeColor);
        Assert.Null(o.NodeStrokeColor);
        Assert.Equal(1, o.NodeStrokeWidth, precision: 6);
        Assert.Equal(2, o.NodeBorderRadius, precision: 6);
        Assert.Null(o.MaskColor);
        Assert.Null(o.NodeScale);
    }
}

// Confirms ReactorFlowProps is data-in / callbacks-out: only Nodes and Edges are required, and
// every optional renderer registry and event callback defaults to null (an inert surface).
public class ReactorFlowPropsDefaultsTests
{
    [Fact]
    public void OnlyNodesAndEdgesAreRequired_EverythingElseIsNull()
    {
        var props = new ReactorFlowProps(
            Nodes: new List<ReactorFlowNode>(),
            Edges: new List<ReactorFlowEdge>());

        Assert.NotNull(props.Nodes);
        Assert.NotNull(props.Edges);
        Assert.Null(props.NodeTypes);
        Assert.Null(props.Viewport);
        Assert.Null(props.OnViewportChange);
        Assert.Null(props.OnNodesChange);
        Assert.Null(props.OnEdgesChange);
        Assert.Null(props.OnNodeClick);
        Assert.Null(props.OnEdgeClick);
        Assert.Null(props.OnConnect);
        Assert.Null(props.IsValidConnection);
        Assert.Null(props.Background);
        Assert.Null(props.Overlays);
        Assert.Null(props.Options);
        Assert.Null(props.EdgeTypes);
        Assert.Null(props.OnReconnect);
        Assert.Null(props.OnNodeDoubleClick);
        Assert.Null(props.OnNodeContextMenu);
        Assert.Null(props.OnNodeDragStart);
        Assert.Null(props.OnNodeDragStop);
        Assert.Null(props.OnEdgeDoubleClick);
        Assert.Null(props.OnPaneClick);
        Assert.Null(props.OnPaneContextMenu);
        Assert.Null(props.OnSelectionChange);
        Assert.Null(props.OnConnectStart);
        Assert.Null(props.OnConnectEnd);
        Assert.Null(props.PortTypes);
    }
}

// Tier-1 coverage for the mini-map viewBox: unioning the viewport world-rect into the bounds is
// what keeps the viewport indicator inside the frame as the user pans away from the nodes.
public class MiniMapViewportUnionTests
{
    [Fact]
    public void ViewportRectExpandsTheFrameBounds()
    {
        var nodes = new List<ReactorFlowNode> { new("a", 0, 0, 100, 50) };

        MiniMapProjection.Frame withoutViewport = MiniMapProjection.Compute(nodes, 200);
        MiniMapProjection.Frame withViewport = MiniMapProjection.Compute(nodes, 200, (-500, -400, 200, 150));

        Assert.Equal(0, withoutViewport.MinX, precision: 6);
        Assert.Equal(0, withoutViewport.MinY, precision: 6);
        Assert.Equal(-500, withViewport.MinX, precision: 6);
        Assert.Equal(-400, withViewport.MinY, precision: 6);
    }
}
