using System.Diagnostics;
using MediRoute.Engine.Graphs;
using MediRoute.Engine.Optimization;
using MediRoute.Engine.Reference;
using MediRoute.Engine.Routing;
using MediRoute.Engine.Sorting;
using MediRoute.Engine.Spatial;

namespace MediRoute.Engine.Benchmarks;

/// <summary>
/// DASH-02: benchmark and impact comparison. Pure engine code (no database, no web), seeded so a run can be reproduced.
/// Every comparison also checks correctness against an oracle and reports mismatches (the targets say zero).
/// </summary>
public static class BenchmarkSuite
{
    public sealed record Options(
        int Seed = 42,
        int RoutePairs = 40,
        int NearestQueries = 12,
        int[]? SyntheticSizes = null,
        int SyntheticQueries = 500,
        int TourInstances = 20,
        int TourStops = 9,
        int[]? SortSizes = null,
        int ImpactScenarios = 100,
        int AmbulancesPerScenario = 6,
        int DeliveryStops = 8,
        double SpeedMetersPerSecond = 8.0);

    public static BenchmarkReport Run(Graph graph, Options? options = null)
    {
        var o = options ?? new Options();
        var total = Stopwatch.StartNew();
        var notes = new List<string>();
        var rng = new Random(o.Seed);

        var nodeIds = graph.Nodes.Select(n => n.Id).OrderBy(i => i).ToList();
        if (nodeIds.Count < 4)
            throw new InvalidOperationException("The map is too small to benchmark.");

        var routes = RunRoutes(graph, nodeIds, rng, o);
        var nearest = RunNearest(graph, nodeIds, rng, o, notes);
        var scale = RunSpatialScale(o);
        var tours = RunTours(graph, nodeIds, rng, o);
        var sorts = RunSorts(o);
        var ambulance = RunAmbulanceImpact(graph, nodeIds, rng, o);
        var delivery = RunDeliveryImpact(graph, nodeIds, rng, o);

        notes.Add("Times are wall-clock on this machine and include JIT warm-up for the first call of each algorithm.");
        notes.Add("The delivery comparison is reported as measured. On small batches the arrival-order tour can already be close to optimal.");
        total.Stop();
        return new BenchmarkReport(DateTime.UtcNow, o.Seed, graph.NodeCount, graph.EdgeCount, total.Elapsed.TotalSeconds,
            routes, nearest, scale, tours, sorts, ambulance, delivery, notes);
    }

    // ------------------------------------------------------------------ (a) Dijkstra vs A*

    private static RouteBenchmark RunRoutes(Graph graph, List<int> ids, Random rng, Options o)
    {
        var dijkstra = new DijkstraRouter(o.SpeedMetersPerSecond);
        var astar = new AStarRouter(o.SpeedMetersPerSecond);
        var pairs = Enumerable.Range(0, o.RoutePairs).Select(_ => (ids[rng.Next(ids.Count)], ids[rng.Next(ids.Count)])).ToList();

        Warm(graph, dijkstra, astar, ids);
        var dResults = new List<RouteResult>();
        var aResults = new List<RouteResult>();
        var sw = Stopwatch.StartNew();
        foreach (var (s, t) in pairs) dResults.Add(dijkstra.FindPath(graph, s, t));
        var dMs = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        foreach (var (s, t) in pairs) aResults.Add(astar.FindPath(graph, s, t));
        var aMs = sw.Elapsed.TotalMilliseconds;

        var mismatches = 0;
        for (var i = 0; i < pairs.Count; i++)
        {
            if (dResults[i].Found != aResults[i].Found || (dResults[i].Found && Math.Abs(dResults[i].Distance - aResults[i].Distance) > 1e-6))
                mismatches++;
        }
        var found = dResults.Where(r => r.Found).ToList();
        var foundA = aResults.Where(r => r.Found).ToList();
        return new RouteBenchmark(pairs.Count,
            found.Count == 0 ? 0 : found.Average(r => r.NodesExplored),
            foundA.Count == 0 ? 0 : foundA.Average(r => r.NodesExplored),
            dMs, aMs, mismatches);
    }

    private static void Warm(Graph graph, DijkstraRouter d, AStarRouter a, List<int> ids)
    {
        d.FindPath(graph, ids[0], ids[^1]);
        a.FindPath(graph, ids[0], ids[^1]);
    }

    // ------------------------------------------------------------------ (b) nearest hospital

    private static NearestBenchmark RunNearest(Graph graph, List<int> ids, Random rng, Options o, List<string> notes)
    {
        var hospitals = graph.Nodes.Where(n => n.Type == NodeType.Hospital).ToList();
        if (hospitals.Count == 0)
        {
            hospitals = graph.Nodes.Where(n => n.Id % 97 == 0).ToList();   // synthetic maps: pretend some nodes are hospitals
            notes.Add("The map has no hospitals, so every 97th node was used as a stand-in for the nearest-resource benchmark.");
        }
        var hospitalIds = hospitals.Select(h => h.Id).ToHashSet();
        var tree = new KdTree(hospitals);
        var router = new DijkstraRouter(o.SpeedMetersPerSecond);
        var sources = Enumerable.Range(0, o.NearestQueries).Select(_ => ids[rng.Next(ids.Count)]).ToList();

        var kd = new List<NearestRoadResult>();
        var sw = Stopwatch.StartNew();
        foreach (var s in sources) kd.Add(SpatialQueries.NearestByRoad(graph, tree, router, s));
        var kdMs = sw.Elapsed.TotalMilliseconds;

        var exhaustive = new List<RouteResult>();
        sw.Restart();
        foreach (var s in sources) exhaustive.Add(router.FindNearest(graph, s, hospitalIds.Contains));
        var exMs = sw.Elapsed.TotalMilliseconds;

        var brute = new List<double>();
        sw.Restart();
        foreach (var s in sources)
        {
            var best = double.PositiveInfinity;
            foreach (var h in hospitals)
            {
                var r = router.FindPath(graph, s, h.Id);
                if (r.Found && r.Distance < best) best = r.Distance;
            }
            brute.Add(best);
        }
        var bruteMs = sw.Elapsed.TotalMilliseconds;

        var mismatches = 0;
        for (var i = 0; i < sources.Count; i++)
        {
            var expected = exhaustive[i].Found ? exhaustive[i].Distance : double.PositiveInfinity;
            var viaKd = kd[i].Route.Found ? kd[i].Route.Distance : double.PositiveInfinity;
            if (Math.Abs(expected - viaKd) > 1e-6 && !(double.IsInfinity(expected) && double.IsInfinity(viaKd))) mismatches++;
            else if (Math.Abs(expected - brute[i]) > 1e-6 && !(double.IsInfinity(expected) && double.IsInfinity(brute[i]))) mismatches++;
        }
        return new NearestBenchmark(sources.Count, hospitals.Count, kdMs, exMs, bruteMs, kd.Average(r => (double)r.CandidatesChecked), mismatches);
    }

    private static List<SpatialScaleBenchmark> RunSpatialScale(Options o)
    {
        var sizes = o.SyntheticSizes ?? new[] { 10_000, 50_000, 100_000 };
        var result = new List<SpatialScaleBenchmark>();
        foreach (var n in sizes)
        {
            var points = SyntheticGraph.RandomPoints(n, 7);
            var rng = new Random(11);
            var queries = Enumerable.Range(0, o.SyntheticQueries).Select(_ => (rng.NextDouble() * 10_000, rng.NextDouble() * 10_000)).ToList();

            var sw = Stopwatch.StartNew();
            var tree = new KdTree(points);
            var build = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            var viaTree = queries.Select(q => tree.NearestXY(q.Item1, q.Item2)!.Id).ToList();
            var treeMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            var viaScan = new List<int>(queries.Count);
            foreach (var (qx, qy) in queries)
            {
                Node? best = null; var bestD = double.PositiveInfinity;
                foreach (var p in points)
                {
                    var dx = p.X - qx; var dy = p.Y - qy;
                    var d = dx * dx + dy * dy;
                    if (d < bestD || (d == bestD && best is not null && p.Id < best.Id)) { bestD = d; best = p; }
                }
                viaScan.Add(best!.Id);
            }
            var scanMs = sw.Elapsed.TotalMilliseconds;

            var mismatches = viaTree.Where((id, i) => id != viaScan[i]).Count();
            result.Add(new SpatialScaleBenchmark(n, queries.Count, build, treeMs, scanMs, mismatches));
        }
        return result;
    }

    // ------------------------------------------------------------------ (c) tours

    private static TourBenchmark RunTours(Graph graph, List<int> ids, Random rng, Options o)
    {
        var strategies = new[] { TourStrategy.AsReceived, TourStrategy.NearestNeighbor, TourStrategy.TwoOpt, TourStrategy.HeldKarp };
        var lengths = strategies.ToDictionary(s => s, _ => new List<double>());
        var times = strategies.ToDictionary(s => s, _ => new List<double>());
        var violations = 0;
        var warehouse = graph.Nodes.FirstOrDefault(n => n.Type == NodeType.Warehouse)?.Id ?? ids[0];
        var stops = Math.Min(o.TourStops, HeldKarpSolver.MaxStops);

        for (var k = 0; k < o.TourInstances; k++)
        {
            var nodes = new List<int> { warehouse };
            while (nodes.Count < stops + 1)
            {
                var c = ids[rng.Next(ids.Count)];
                if (!nodes.Contains(c)) nodes.Add(c);
            }
            var matrix = DistanceMatrix.Build(graph, nodes);
            var len = new Dictionary<TourStrategy, double>();
            foreach (var s in strategies)
            {
                var sw = Stopwatch.StartNew();
                var tour = s == TourStrategy.HeldKarp
                    ? new HeldKarpSolver().Solve(matrix)
                    : TourPlanner.Plan(matrix, s);
                sw.Stop();
                len[s] = TourMath.Length(matrix, tour);
                lengths[s].Add(len[s]);
                times[s].Add(sw.Elapsed.TotalMilliseconds);
            }
            // rules of the targets: 2-opt <= nearest neighbour, Held-Karp <= 2-opt
            if (len[TourStrategy.TwoOpt] > len[TourStrategy.NearestNeighbor] + 1e-6) violations++;
            if (len[TourStrategy.HeldKarp] > len[TourStrategy.TwoOpt] + 1e-6) violations++;
        }
        var rows = strategies.Select(s => new TourStrategyResult(Label(s), lengths[s].Average(), times[s].Average())).ToList();
        return new TourBenchmark(o.TourInstances, stops, rows, violations);
    }

    private static string Label(TourStrategy s) => s switch
    {
        TourStrategy.AsReceived => "As received (arrival order)",
        TourStrategy.NearestNeighbor => "Nearest neighbour",
        TourStrategy.TwoOpt => "Nearest neighbour + 2-opt",
        TourStrategy.HeldKarp => "Held-Karp (exact)",
        _ => s.ToString()
    };

    // ------------------------------------------------------------------ (d) sorting

    private static List<SortBenchmarkRow> RunSorts(Options o)
    {
        var sizes = o.SortSizes ?? new[] { 1_000, 10_000, 100_000 };
        var rows = new List<SortBenchmarkRow>();
        foreach (var n in sizes)
        {
            var rng = new Random(5);
            var data = Enumerable.Range(0, n).Select(_ => rng.Next()).ToArray();
            var expected = (int[])data.Clone();
            Array.Sort(expected);

            var merge = (int[])data.Clone();
            var sw = Stopwatch.StartNew();
            MergeSort.Sort(merge, (a, b) => a.CompareTo(b));
            var mergeMs = sw.Elapsed.TotalMilliseconds;

            var quick = (int[])data.Clone();
            sw.Restart();
            QuickSort.Sort(quick, (a, b) => a.CompareTo(b));
            var quickMs = sw.Elapsed.TotalMilliseconds;

            var builtIn = (int[])data.Clone();
            sw.Restart();
            Array.Sort(builtIn);
            var builtMs = sw.Elapsed.TotalMilliseconds;

            rows.Add(new SortBenchmarkRow(n, mergeMs, quickMs, builtMs, merge.SequenceEqual(expected), quick.SequenceEqual(expected)));
        }
        return rows;
    }

    // ------------------------------------------------------------------ (e) impact comparison

    private static AmbulanceImpact RunAmbulanceImpact(Graph graph, List<int> ids, Random rng, Options o)
    {
        var router = new DijkstraRouter(o.SpeedMetersPerSecond);
        var nearestEta = new List<double>(); var firstEta = new List<double>();
        var nearestLen = new List<double>(); var firstLen = new List<double>();
        var worse = 0;
        var done = 0;

        for (var s = 0; s < o.ImpactScenarios; s++)
        {
            var incident = ids[rng.Next(ids.Count)];
            var ambulances = new List<int>();
            while (ambulances.Count < o.AmbulancesPerScenario)
            {
                var c = ids[rng.Next(ids.Count)];
                if (!ambulances.Contains(c)) ambulances.Add(c);
            }
            var set = ambulances.ToHashSet();
            var nearest = router.FindNearest(graph, incident, set.Contains);
            var first = router.FindPath(graph, incident, ambulances[0]);   // naive baseline: the first free unit in the list
            if (!nearest.Found || !first.Found) continue;
            done++;
            nearestEta.Add(nearest.EtaSeconds); firstEta.Add(first.EtaSeconds);
            nearestLen.Add(nearest.Distance); firstLen.Add(first.Distance);
            if (nearest.Distance > first.Distance + 1e-6) worse++;
        }
        return new AmbulanceImpact(done, Distribution.Of(nearestEta), Distribution.Of(firstEta),
            Distribution.Of(nearestLen), Distribution.Of(firstLen), worse);
    }

    private static DeliveryImpact RunDeliveryImpact(Graph graph, List<int> ids, Random rng, Options o)
    {
        var warehouse = graph.Nodes.FirstOrDefault(n => n.Type == NodeType.Warehouse)?.Id ?? ids[0];
        var stops = Math.Min(o.DeliveryStops, HeldKarpSolver.MaxStops);
        var arrival = new List<double>(); var optimised = new List<double>();
        var worse = 0;
        var done = 0;

        for (var s = 0; s < o.ImpactScenarios; s++)
        {
            var nodes = new List<int> { warehouse };
            while (nodes.Count < stops + 1)
            {
                var c = ids[rng.Next(ids.Count)];
                if (!nodes.Contains(c)) nodes.Add(c);
            }
            var matrix = DistanceMatrix.Build(graph, nodes);
            var a = TourMath.Length(matrix, TourPlanner.Plan(matrix, TourStrategy.AsReceived));
            var b = TourMath.Length(matrix, TourPlanner.Plan(matrix, TourStrategy.Auto));
            if (a >= TourMath.Penalty || b >= TourMath.Penalty) continue;   // unreachable stop in this scenario
            done++;
            arrival.Add(a); optimised.Add(b);
            if (b > a + 1e-6) worse++;
        }
        return new DeliveryImpact(done, stops, Distribution.Of(arrival), Distribution.Of(optimised),
            Distribution.Of(arrival.Select(x => x / o.SpeedMetersPerSecond).ToList()),
            Distribution.Of(optimised.Select(x => x / o.SpeedMetersPerSecond).ToList()), worse);
    }
}
