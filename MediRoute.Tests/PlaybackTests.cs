using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;

namespace MediRoute.Tests;

/// <summary>MAP-06 / A-9: vehicle position from distance travelled along a route.</summary>
public class PlaybackTests
{
    [Fact]
    public void Position_IsInterpolatedAlongTheRoute()
    {
        var g = TestSupport.Line(100, 100);   // nodes 0, 1, 2 at x = 0, 100, 200
        var path = new[] { 0, 1, 2 };

        var start = RoutePlayback.At(g, path, 0);
        Assert.False(start.Finished);
        Assert.Equal(0, start.Lon, 9);

        var mid = RoutePlayback.At(g, path, 150);
        Assert.False(mid.Finished);
        Assert.Equal(1, mid.LastNodeIndex);
        Assert.Equal(150 / 111_320.0, mid.Lon, 7);
        Assert.Equal(50, mid.RemainingMeters, 6);

        var end = RoutePlayback.At(g, path, 5000);
        Assert.True(end.Finished);
        Assert.Equal(200 / 111_320.0, end.Lon, 7);
        Assert.Equal(0, end.RemainingMeters);
        Assert.Single(end.RemainingPoints);
    }

    [Fact]
    public void Position_FollowsRoadCurvePoints()
    {
        var g = new Graph();
        g.AddNode(new Node(1, 0, 0, NodeType.Junction, null, 0, 0));
        g.AddNode(new Node(2, 100, 0, NodeType.Junction, null, 0, 0.002));
        g.AddEdge(new Edge(1, 1, 2, 100, null, new List<double[]> { new[] { 0.001, 0.001 } }));   // bends north in the middle

        var half = RoutePlayback.At(g, new[] { 1, 2 }, 50);
        Assert.True(half.Lat > 0.0004);   // it is up on the bend, not on the straight line (lat 0)
    }

    [Fact]
    public void BadInput_NeverThrows()
    {
        var g = TestSupport.Line(10);
        Assert.True(RoutePlayback.At(g, Array.Empty<int>(), 10).Finished);
        Assert.True(RoutePlayback.At(g, new[] { 99, 98 }, 10).Finished);
        Assert.False(RoutePlayback.At(g, new[] { 0, 1 }, double.NaN).Finished);
        Assert.False(RoutePlayback.At(g, new[] { 0, 1 }, -50).Finished);
        Assert.True(RoutePlayback.At(g, new[] { 0 }, 3).Finished);
    }

    [Fact]
    public void BlockedEdgeStillOnAnOldPath_CountsWithItsPlainLength()
    {
        var g = TestSupport.Line(100, 100);
        g.SetEdgeStatus(0, EdgeStatus.Blocked);
        Assert.Equal(200, RoutePlayback.PathLength(g, new[] { 0, 1, 2 }), 6);
        Assert.Equal(100, RoutePlayback.DistanceToIndex(g, new[] { 0, 1, 2 }, 1), 6);
    }
}
