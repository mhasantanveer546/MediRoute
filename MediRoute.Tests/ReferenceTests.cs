using MediRoute.Engine.Graphs;
using MediRoute.Engine.Reference;

namespace MediRoute.Tests;

/// <summary>Tests for the temporary baselines. They become the oracles for your own Dijkstra and KD-tree.</summary>
public class ReferenceTests
{
    // 1 --10-- 2 --10-- 3, plus a long direct edge 1 --50-- 3, and an isolated node 9.
    private static Graph Sample()
    {
        var g = new Graph();
        g.AddNode(new Node(1, 0, 0, NodeType.Junction, null, Lat: 0.0, Lon: 0.0));
        g.AddNode(new Node(2, 10, 0, NodeType.Hospital, null, Lat: 0.0, Lon: 0.1));
        g.AddNode(new Node(3, 20, 0, NodeType.Hospital, null, Lat: 0.0, Lon: 0.2));
        g.AddNode(new Node(9, 500, 500, NodeType.Junction, null, Lat: 1.0, Lon: 1.0));
        g.AddEdge(new Edge(1, 1, 2, 10));
        g.AddEdge(new Edge(2, 2, 3, 10));
        g.AddEdge(new Edge(3, 1, 3, 50));
        return g;
    }

    [Fact]
    public void FindPath_TakesTheShorterWayAround()
    {
        var r = new ReferenceRouter(10).FindPath(Sample(), 1, 3);

        Assert.True(r.Found);
        Assert.Equal(new[] { 1, 2, 3 }, r.Path);
        Assert.Equal(20, r.Distance);
        Assert.Equal(2, r.EtaSeconds);   // 20 m at 10 m/s
    }

    [Fact]
    public void FindPath_Unreachable_ReturnsNoRoute()
    {
        Assert.False(new ReferenceRouter().FindPath(Sample(), 1, 9).Found);
    }

    [Fact]
    public void FindPath_SourceEqualsTarget_IsZeroLength()
    {
        var r = new ReferenceRouter().FindPath(Sample(), 2, 2);
        Assert.True(r.Found);
        Assert.Equal(0, r.Distance);
    }

    [Fact]
    public void FindNearest_StopsAtTheClosestMatchingNode()
    {
        var r = new ReferenceRouter().FindNearest(Sample(), 1, n => n == 2 || n == 3);
        Assert.Equal(2, r.Path[^1]);
    }

    [Fact]
    public void BruteForceIndex_ReturnsTheClosestNode()
    {
        var index = new BruteForceIndex(Sample());
        Assert.Equal(3, index.Nearest(0.0, 0.19).Id);
        Assert.Equal(1, index.Nearest(0.01, 0.0).Id);
    }
}
