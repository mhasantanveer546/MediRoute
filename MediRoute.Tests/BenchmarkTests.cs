using MediRoute.Engine.Benchmarks;

namespace MediRoute.Tests;

/// <summary>DASH-02: the benchmark suite runs on a seeded map, is reproducible, and its checks come out clean.</summary>
public class BenchmarkTests
{
    private static BenchmarkSuite.Options Small => new(
        Seed: 7, RoutePairs: 10, NearestQueries: 4, SyntheticSizes: new[] { 2000 }, SyntheticQueries: 50,
        TourInstances: 5, TourStops: 6, SortSizes: new[] { 500, 2000 }, ImpactScenarios: 20, AmbulancesPerScenario: 4, DeliveryStops: 6);

    [Fact]
    public void Suite_RunsAndAllCorrectnessChecksPass()
    {
        var g = SyntheticGraph.Grid(20, 20, 1, hospitalEvery: 41);
        var report = BenchmarkSuite.Run(g, Small);

        Assert.Equal(0, report.Routes.CostMismatches);
        Assert.Equal(0, report.Nearest.Mismatches);
        Assert.All(report.SpatialScale, r => Assert.Equal(0, r.Mismatches));
        Assert.Equal(0, report.Tours.RuleViolations);
        Assert.All(report.Sorts, r => Assert.True(r.MergeCorrect && r.QuickCorrect));
        Assert.Equal(0, report.Ambulance.ScenariosNearestWorse);
        Assert.Equal(0, report.Delivery.ScenariosOptimisedWorse);
        Assert.True(report.Ambulance.Scenarios > 0);
        Assert.True(report.Routes.AStarAvgNodes <= report.Routes.DijkstraAvgNodes);
        Assert.True(report.Ambulance.NearestEtaSeconds.Mean <= report.Ambulance.FirstAvailableEtaSeconds.Mean + 1e-9);
    }

    [Fact]
    public void SameSeed_GivesTheSameImpactNumbers()
    {
        var g = SyntheticGraph.Grid(15, 15, 2, hospitalEvery: 37);
        var a = BenchmarkSuite.Run(g, Small);
        var b = BenchmarkSuite.Run(g, Small);
        Assert.Equal(a.Ambulance.NearestRouteMeters.Mean, b.Ambulance.NearestRouteMeters.Mean, 9);
        Assert.Equal(a.Delivery.OptimisedMeters.Mean, b.Delivery.OptimisedMeters.Mean, 9);
    }

    [Fact]
    public void TinyMap_IsRejectedWithAClearError()
        => Assert.Throws<InvalidOperationException>(() => BenchmarkSuite.Run(TestSupport.Line(10), Small));

    [Fact]
    public void Distribution_ComputesMeanMedianAndPercentiles()
    {
        var d = Distribution.Of(new double[] { 1, 2, 3, 4, 100 });
        Assert.Equal(22, d.Mean, 9);
        Assert.Equal(3, d.Median);
        Assert.Equal(1, d.Min);
        Assert.Equal(100, d.Max);
        Assert.Equal(0, Distribution.Of(Array.Empty<double>()).Mean);
    }
}
