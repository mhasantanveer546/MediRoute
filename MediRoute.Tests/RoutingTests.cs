using MediRoute.Engine.Graphs;
using MediRoute.Engine.Reference;
using MediRoute.Engine.Routing;

namespace MediRoute.Tests;

/// <summary>ROUTE-01, ROUTE-02, ROUTE-03, ROUTE-05, ROUTE-06, DISP-02 (Appendix C).</summary>
public class RoutingTests
{
    private static List<(int, int)> Pairs(Graph g, int count, int seed)
    {
        var rng = new Random(seed);
        var ids = g.Nodes.Select(n => n.Id).ToList();
        return Enumerable.Range(0, count).Select(_ => (ids[rng.Next(ids.Count)], ids[rng.Next(ids.Count)])).ToList();
    }

    [Fact]
    public void Dijkstra_EqualsBellmanFordAndTheReferenceRouter()
    {
        var g = TestSupport.Grid(10, 10, 4);
        var dijkstra = new DijkstraRouter(10);
        var reference = new ReferenceRouter(10);
        foreach (var (s, t) in Pairs(g, 60, 1))
        {
            var mine = dijkstra.FindPath(g, s, t);
            Assert.True(mine.Found);
            Assert.Equal(TestSupport.BellmanFord(g, s, t), mine.Distance, 6);
            Assert.Equal(reference.FindPath(g, s, t).Distance, mine.Distance, 6);
        }
    }

    [Fact]
    public void AStar_CostEqualsDijkstra_AndExploresNoMoreNodesOnAverage()
    {
        var g = TestSupport.Grid(30, 30, 8);
        var dijkstra = new DijkstraRouter();
        var astar = new AStarRouter();
        double dNodes = 0, aNodes = 0;
        foreach (var (s, t) in Pairs(g, 40, 2))
        {
            var d = dijkstra.FindPath(g, s, t);
            var a = astar.FindPath(g, s, t);
            Assert.Equal(d.Distance, a.Distance, 6);
            dNodes += d.NodesExplored; aNodes += a.NodesExplored;
        }
        Assert.True(aNodes <= dNodes);
    }

    [Fact]
    public void Path_IsContinuous_AndEtaIsDistanceOverSpeed()
    {
        var g = TestSupport.Grid(12, 12, 5);
        var r = new DijkstraRouter(5).FindPath(g, 0, 143);
        Assert.True(r.Found);
        Assert.Equal(0, r.Path[0]);
        Assert.Equal(143, r.Path[^1]);
        for (var i = 1; i < r.Path.Count; i++) Assert.NotNull(g.FindEdge(r.Path[i - 1], r.Path[i]));
        Assert.Equal(r.Distance / 5, r.EtaSeconds, 6);
    }

    [Fact]
    public void Unreachable_UnknownNodes_EmptyGraph_AndSameNode_NeverCrash()
    {
        var g = TestSupport.Line(10, 10);
        g.AddNode(new Node(99, 500, 500, NodeType.Junction, null));
        foreach (IRouter router in new IRouter[] { new DijkstraRouter(), new AStarRouter(), new ReferenceRouter() })
        {
            Assert.False(router.FindPath(g, 0, 99).Found);
            Assert.False(router.FindPath(g, 0, 12345).Found);
            Assert.False(router.FindPath(g, -5, 0).Found);
            Assert.False(router.FindPath(new Graph(), 0, 1).Found);
            var same = router.FindPath(g, 1, 1);
            Assert.True(same.Found);
            Assert.Equal(0, same.Distance);
            Assert.Equal(new[] { 1 }, same.Path);
        }
    }

    [Fact]
    public void BlockedEdge_IsNeverUsed_InEitherDirection()
    {
        // square 0-1-2-3-0, shortest 0 -> 2 is via 1 (20) or via 3 (30)
        var g = new Graph();
        g.AddNode(new Node(0, 0, 0, NodeType.Junction, null));
        g.AddNode(new Node(1, 10, 0, NodeType.Junction, null));
        g.AddNode(new Node(2, 20, 0, NodeType.Junction, null));
        g.AddNode(new Node(3, 10, -5, NodeType.Junction, null));
        g.AddEdge(new Edge(0, 0, 1, 10));
        g.AddEdge(new Edge(1, 1, 2, 10));
        g.AddEdge(new Edge(2, 0, 3, 15));
        g.AddEdge(new Edge(3, 3, 2, 15));

        var router = new DijkstraRouter();
        Assert.Equal(new[] { 0, 1, 2 }, router.FindPath(g, 0, 2).Path);

        g.SetEdgeStatus(1, EdgeStatus.Blocked);
        Assert.Equal(new[] { 0, 3, 2 }, router.FindPath(g, 0, 2).Path);
        Assert.Equal(new[] { 2, 3, 0 }, router.FindPath(g, 2, 0).Path);   // other direction too (A-10)

        g.SetEdgeStatus(0, EdgeStatus.Blocked);
        g.SetEdgeStatus(2, EdgeStatus.Blocked);
        Assert.False(router.FindPath(g, 0, 2).Found);

        g.SetEdgeStatus(0, EdgeStatus.Open);
        g.SetEdgeStatus(1, EdgeStatus.Open);
        Assert.Equal(20, router.FindPath(g, 0, 2).Distance, 6);
    }

    [Fact]
    public void CongestedEdge_CostsThreeTimesAsMuch()
    {
        var g = TestSupport.Line(100, 100);
        g.SetEdgeStatus(0, EdgeStatus.Congested);
        Assert.Equal(400, new DijkstraRouter().FindPath(g, 0, 2).Distance, 6);
        Assert.Equal(400, new AStarRouter().FindPath(g, 2, 0).Distance, 6);
    }

    [Fact]
    public void AllRoutersAgree_AfterRandomBlockingAndCongestion()
    {
        var g = TestSupport.Grid(14, 14, 12);
        var rng = new Random(7);
        foreach (var e in g.Edges.ToList())
        {
            var roll = rng.NextDouble();
            if (roll < 0.12) g.SetEdgeStatus(e.Id, EdgeStatus.Blocked);
            else if (roll < 0.30) g.SetEdgeStatus(e.Id, EdgeStatus.Congested);
        }
        var d = new DijkstraRouter(); var a = new AStarRouter(); var r = new ReferenceRouter();
        foreach (var (s, t) in Pairs(g, 80, 3))
        {
            var expected = TestSupport.BellmanFord(g, s, t);
            var rd = d.FindPath(g, s, t); var ra = a.FindPath(g, s, t); var rr = r.FindPath(g, s, t);
            Assert.Equal(!double.IsInfinity(expected), rd.Found);
            Assert.Equal(rd.Found, ra.Found);
            Assert.Equal(rd.Found, rr.Found);
            if (rd.Found)
            {
                Assert.Equal(expected, rd.Distance, 6);
                Assert.Equal(expected, ra.Distance, 6);
                Assert.Equal(expected, rr.Distance, 6);
            }
        }
    }

    [Fact]
    public void FindNearest_StopsAtTheNearestMatchingNode_AndEqualsTheReference()
    {
        var g = TestSupport.Grid(15, 15, 6);
        var targets = new HashSet<int> { 17, 90, 140, 200 };
        var d = new DijkstraRouter(); var r = new ReferenceRouter();
        foreach (var (s, _) in Pairs(g, 30, 4))
        {
            var mine = d.FindNearest(g, s, targets.Contains);
            var theirs = r.FindNearest(g, s, targets.Contains);
            Assert.Equal(theirs.Found, mine.Found);
            Assert.Equal(theirs.Distance, mine.Distance, 6);
            Assert.True(targets.Contains(mine.Path[^1]));
        }
    }

    [Fact]
    public void DistancesTo_ReturnsRoadDistanceOfEveryReachableTarget()
    {
        var g = TestSupport.Grid(10, 10, 3);
        var found = DijkstraRouter.DistancesTo(g, 0, new[] { 5, 55, 99, 12345 });
        Assert.Equal(3, found.Count);
        Assert.Equal(new DijkstraRouter().FindPath(g, 0, 99).Distance, found[99], 6);
    }

    [Fact]
    public void CachedRouter_ReturnsCachedAnswers_AndForgetsThemWhenAnEdgeChanges()
    {
        var g = TestSupport.Line(10, 10);
        var cached = new CachedRouter(new DijkstraRouter(), 8);
        Assert.Equal(20, cached.FindPath(g, 0, 2).Distance, 6);
        cached.FindPath(g, 0, 2);
        Assert.Equal(1, cached.Hits);
        Assert.Equal(1, cached.Misses);

        g.SetEdgeStatus(0, EdgeStatus.Blocked);
        Assert.False(cached.FindPath(g, 0, 2).Found);   // not the stale cached answer
        Assert.Equal(2, cached.Misses);
    }

    [Fact]
    public void RoutePlanning_PathThrough_VisitsWaypointsInOrder_AndFailsWhenOneIsUnreachable()
    {
        var g = TestSupport.Line(10, 10, 10, 10);
        var planned = RoutePlanning.PathThrough(new DijkstraRouter(), g, 0, new[] { 3, 1, 0 });
        Assert.True(planned.Ok);
        Assert.Equal(new[] { 0, 1, 2, 3, 2, 1, 0 }, planned.Path);
        Assert.Equal(new[] { 3, 1, 0 }, planned.Waypoints.Select(w => w.Node));
        Assert.Equal(new[] { 3, 5, 6 }, planned.Waypoints.Select(w => w.Index));
        Assert.Equal(60, planned.Distance, 6);

        g.SetEdgeStatus(1, EdgeStatus.Blocked);
        Assert.False(RoutePlanning.PathThrough(new DijkstraRouter(), g, 0, new[] { 3 }).Ok);
        Assert.Equal("3:3,1:5", RoutePlanning.EncodeWaypoints(new[] { (3, 3), (1, 5) }));
        Assert.Equal(new[] { (3, 3), (1, 5) }, RoutePlanning.DecodeWaypoints("3:3,1:5,junk"));
    }
}
