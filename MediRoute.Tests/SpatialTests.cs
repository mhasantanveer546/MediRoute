using MediRoute.Engine.Benchmarks;
using MediRoute.Engine.Graphs;
using MediRoute.Engine.Reference;
using MediRoute.Engine.Routing;
using MediRoute.Engine.Spatial;

namespace MediRoute.Tests;

/// <summary>MAP-04, SPATIAL-01 to SPATIAL-03 (Appendix C).</summary>
public class SpatialTests
{
    private static Node BruteNearestXY(IReadOnlyList<Node> pts, double x, double y)
    {
        Node? best = null; var bestD = double.PositiveInfinity;
        foreach (var p in pts)
        {
            var d = (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y);
            if (d < bestD || (d == bestD && p.Id < best!.Id)) { bestD = d; best = p; }
        }
        return best!;
    }

    [Fact]
    public void KdTree_NearestEqualsBruteForce_OnRandomPoints()
    {
        var pts = SyntheticGraph.RandomPoints(3000, 21);
        var tree = new KdTree(pts);
        var rng = new Random(2);
        for (var i = 0; i < 500; i++)
        {
            double x = rng.NextDouble() * 11_000 - 500, y = rng.NextDouble() * 11_000 - 500;
            Assert.Equal(BruteNearestXY(pts, x, y).Id, tree.NearestXY(x, y)!.Id);
        }
    }

    [Fact]
    public void KdTree_TiesGoToTheLowerId_AndDuplicatesDoNotBreakIt()
    {
        var pts = new List<Node>
        {
            new(5, 10, 10, NodeType.Junction, null), new(3, 10, 10, NodeType.Junction, null),
            new(9, 10, 10, NodeType.Junction, null), new(1, 50, 50, NodeType.Junction, null)
        };
        Assert.Equal(3, new KdTree(pts).NearestXY(10, 10)!.Id);
    }

    [Fact]
    public void KdTree_EmptyAndSingle_AreSafe()
    {
        var empty = new KdTree(Array.Empty<Node>());
        Assert.Null(empty.NearestXY(0, 0));
        Assert.Throws<InvalidOperationException>(() => empty.Nearest(0, 0));
        Assert.Empty(empty.KNearestXY(0, 0, 3));
        Assert.Empty(empty.NearestFirstXY(0, 0));

        var one = new KdTree(new[] { new Node(4, 1, 1, NodeType.Hospital, null) });
        Assert.Equal(4, one.NearestXY(100, 100)!.Id);
    }

    [Fact]
    public void KdTree_KNearest_EqualsTheKClosestByBruteForce()
    {
        var pts = SyntheticGraph.RandomPoints(2000, 5);
        var tree = new KdTree(pts);
        var rng = new Random(8);
        for (var i = 0; i < 100; i++)
        {
            double x = rng.NextDouble() * 10_000, y = rng.NextDouble() * 10_000;
            var expected = pts.OrderBy(p => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y)).ThenBy(p => p.Id).Take(7).Select(p => p.Id).ToList();
            Assert.Equal(expected, tree.KNearestXY(x, y, 7).Select(n => n.Id).ToList());
        }
        Assert.Empty(tree.KNearestXY(0, 0, 0));
        Assert.Equal(2000, tree.KNearestXY(0, 0, 99999).Count);
    }

    [Fact]
    public void KdTree_NearestFirst_YieldsIncreasingDistance_AppliesThePredicateLazily()
    {
        var pts = SyntheticGraph.RandomPoints(1500, 13);
        var tree = new KdTree(pts);
        double x = 4000, y = 6000;
        var evaluated = 0;
        var firstFive = tree.NearestFirstXY(x, y, n => { evaluated++; return n.Id % 3 == 0; }).Take(5).ToList();

        var expected = pts.Where(p => p.Id % 3 == 0).OrderBy(p => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y)).ThenBy(p => p.Id).Take(5).Select(p => p.Id).ToList();
        Assert.Equal(expected, firstFive.Select(n => n.Id).ToList());
        Assert.True(evaluated < pts.Count / 4);   // lazy: the predicate was not run on the whole set

        var all = tree.NearestFirstXY(x, y).Select(n => (n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y)).ToList();
        Assert.Equal(pts.Count, all.Count);
        for (var i = 1; i < all.Count; i++) Assert.True(all[i - 1] <= all[i] + 1e-9);
    }

    [Fact]
    public void KdTree_LatLonQueryMatchesTheBruteForceIndex_OnAMapWithConsistentCoordinates()
    {
        var g = TestSupport.Grid(25, 25, 3);
        var tree = new KdTree(g.Nodes);
        var brute = new BruteForceIndex(g);
        var rng = new Random(1);
        var nodes = g.Nodes.ToList();
        for (var i = 0; i < 200; i++)
        {
            var n = nodes[rng.Next(nodes.Count)];
            var lat = n.Lat + (rng.NextDouble() - 0.5) * 0.0006;
            var lon = n.Lon + (rng.NextDouble() - 0.5) * 0.0006;
            var viaTree = tree.Nearest(lat, lon);
            var viaBrute = brute.Nearest(lat, lon);
            if (viaTree.Id != viaBrute.Id)   // only allowed when the two are practically equally close
            {
                var dTree = Math.Pow(viaTree.Lat - lat, 2) + Math.Pow((viaTree.Lon - lon) * Math.Cos(lat * Math.PI / 180), 2);
                var dBrute = Math.Pow(viaBrute.Lat - lat, 2) + Math.Pow((viaBrute.Lon - lon) * Math.Cos(lat * Math.PI / 180), 2);
                Assert.True(Math.Abs(dTree - dBrute) < 1e-12);
            }
        }
    }

    [Fact]
    public void RoadSnapper_AcceptsTapsNearARoad_AndRejectsTapsFarFromAnyRoad()
    {
        var g = TestSupport.Grid(10, 10, 2);
        var snapper = new RoadSnapper(g, new KdTree(g.Nodes));
        var n = g.GetNode(44);

        var near = snapper.Snap(n.Lat + 0.0002, n.Lon);
        Assert.NotNull(near);
        Assert.True(near!.WithinRange);

        var far = snapper.Snap(n.Lat + 0.1, n.Lon + 0.1);   // about 15 km away
        Assert.NotNull(far);
        Assert.False(far!.WithinRange);
        Assert.True(far.DistanceToRoadMeters > 600);

        Assert.Null(snapper.Snap(double.NaN, 0));
    }

    [Fact]
    public void NearestByRoad_EqualsTheExhaustiveSearch_WithAndWithoutBlockedAndCongestedEdges()
    {
        var g = SyntheticGraph.Grid(30, 30, 9, hospitalEvery: 53);
        var hospitals = g.Nodes.Where(n => n.Type == NodeType.Hospital).ToList();
        var ids = hospitals.Select(h => h.Id).ToHashSet();
        var tree = new KdTree(hospitals);
        var router = new DijkstraRouter();
        var reference = new ReferenceRouter();
        var rng = new Random(4);
        var nodeIds = g.Nodes.Select(n => n.Id).ToList();

        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 40; i++)
            {
                var s = nodeIds[rng.Next(nodeIds.Count)];
                var mine = SpatialQueries.NearestByRoad(g, tree, router, s);
                var oracle = reference.FindNearest(g, s, ids.Contains);
                Assert.Equal(oracle.Found, mine.Route.Found);
                if (oracle.Found) Assert.Equal(oracle.Distance, mine.Route.Distance, 6);
            }
            foreach (var e in g.Edges.ToList())   // second round: damaged map
            {
                var roll = rng.NextDouble();
                if (roll < 0.10) g.SetEdgeStatus(e.Id, EdgeStatus.Blocked);
                else if (roll < 0.25) g.SetEdgeStatus(e.Id, EdgeStatus.Congested);
            }
        }
    }

    [Fact]
    public void NearestByRoad_PredicateSkipsUnsuitableHospitals_AndNoCandidateGivesNoRoute()
    {
        var g = SyntheticGraph.Grid(20, 20, 3, hospitalEvery: 61);
        var hospitals = g.Nodes.Where(n => n.Type == NodeType.Hospital).ToList();
        var tree = new KdTree(hospitals);
        var router = new DijkstraRouter();

        var unrestricted = SpatialQueries.NearestByRoad(g, tree, router, 0);
        var restricted = SpatialQueries.NearestByRoad(g, tree, router, 0, n => n.Id != unrestricted.Target!.Id);
        Assert.NotEqual(unrestricted.Target!.Id, restricted.Target!.Id);
        Assert.True(restricted.Route.Distance >= unrestricted.Route.Distance);

        var none = SpatialQueries.NearestByRoad(g, tree, router, 0, _ => false);
        Assert.False(none.Route.Found);
        Assert.Null(none.Target);
        Assert.False(SpatialQueries.NearestByRoad(g, tree, router, -1).Route.Found);
    }
}
