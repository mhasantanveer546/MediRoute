namespace MediRoute.Engine.Benchmarks;

public sealed record Distribution(double Mean, double Median, double P90, double Min, double Max)
{
    public static Distribution Of(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return new Distribution(0, 0, 0, 0, 0);
        var s = values.OrderBy(v => v).ToList();
        double Q(double p) => s[(int)Math.Min(s.Count - 1, Math.Floor(p * (s.Count - 1) + 0.5))];
        return new Distribution(s.Average(), Q(0.5), Q(0.9), s[0], s[^1]);
    }
}

/// <summary>(a) Dijkstra against A* on random pairs.</summary>
public sealed record RouteBenchmark(int Pairs, double DijkstraAvgNodes, double AStarAvgNodes, double DijkstraTotalMs, double AStarTotalMs, int CostMismatches);

/// <summary>(b) nearest hospital: KD-tree with the stopping rule, exhaustive multi-target Dijkstra, brute force (a road search to every hospital).</summary>
public sealed record NearestBenchmark(int Queries, int Candidates, double KdTreeTotalMs, double ExhaustiveTotalMs, double BruteForceTotalMs, double KdTreeAvgCandidates, int Mismatches);

/// <summary>(b) KD-tree against a linear scan on synthetic points.</summary>
public sealed record SpatialScaleBenchmark(int Points, int Queries, double BuildMs, double KdTreeQueryMs, double LinearScanQueryMs, int Mismatches);

/// <summary>(c) tour quality and time per strategy over random delivery batches.</summary>
public sealed record TourStrategyResult(string Strategy, double AvgLengthMeters, double AvgMs);
public sealed record TourBenchmark(int Instances, int Stops, IReadOnlyList<TourStrategyResult> Strategies, int RuleViolations);

/// <summary>(d) sorting time for random integers.</summary>
public sealed record SortBenchmarkRow(int Size, double MergeMs, double QuickMs, double BuiltInMs, bool MergeCorrect, bool QuickCorrect);

/// <summary>(e) impact comparison on seeded scenarios against naive baselines.</summary>
public sealed record AmbulanceImpact(int Scenarios, Distribution NearestEtaSeconds, Distribution FirstAvailableEtaSeconds,
    Distribution NearestRouteMeters, Distribution FirstAvailableRouteMeters, int ScenariosNearestWorse);
public sealed record DeliveryImpact(int Scenarios, int Stops, Distribution ArrivalOrderMeters, Distribution OptimisedMeters,
    Distribution ArrivalOrderEtaSeconds, Distribution OptimisedEtaSeconds, int ScenariosOptimisedWorse);

public sealed record BenchmarkReport(
    DateTime GeneratedUtc,
    int Seed,
    int Nodes,
    int Edges,
    double TotalSeconds,
    RouteBenchmark Routes,
    NearestBenchmark Nearest,
    IReadOnlyList<SpatialScaleBenchmark> SpatialScale,
    TourBenchmark Tours,
    IReadOnlyList<SortBenchmarkRow> Sorts,
    AmbulanceImpact Ambulance,
    DeliveryImpact Delivery,
    IReadOnlyList<string> Notes);
