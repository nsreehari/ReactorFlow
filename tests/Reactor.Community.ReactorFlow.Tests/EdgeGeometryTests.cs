using Reactor.Community.ReactorFlow;
using Xunit;

namespace Reactor.Community.ReactorFlow.Tests;

// Tier-1 coverage for the pure edge-routing primitives behind the GetBezierPath /
// GetSmoothStepPath / GetStepPath / GetStraightPath family. The full path builders allocate WinUI
// XAML PathGeometry and so are exercised by the Tier-2 UI fixtures; the side->direction and
// vector-normalization math underneath them is pure and lives here.
public class EdgeGeometryPrimitiveTests
{
    [Theory]
    [InlineData(ReactorFlowPosition.Top, 0, -1)]
    [InlineData(ReactorFlowPosition.Bottom, 0, 1)]
    [InlineData(ReactorFlowPosition.Left, -1, 0)]
    [InlineData(ReactorFlowPosition.Right, 1, 0)]
    public void Dir_MapsSideToOutwardUnitVector(ReactorFlowPosition side, double x, double y)
    {
        (double dx, double dy) = ReactorFlowEdgeGeometry.Dir(side);

        Assert.Equal(x, dx, precision: 6);
        Assert.Equal(y, dy, precision: 6);
    }

    [Fact]
    public void Normalize_ScalesToUnitLength()
    {
        (double x, double y) = ReactorFlowEdgeGeometry.Normalize((3, 4));

        Assert.Equal(0.6, x, precision: 6);
        Assert.Equal(0.8, y, precision: 6);
    }

    [Fact]
    public void Normalize_ZeroVector_FallsBackToRight()
    {
        (double x, double y) = ReactorFlowEdgeGeometry.Normalize((0, 0));

        Assert.Equal(1, x, precision: 6);
        Assert.Equal(0, y, precision: 6);
    }
}
