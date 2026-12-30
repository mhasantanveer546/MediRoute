using MediRoute.Engine.Optimization;

namespace MediRoute.Tests;

/// <summary>DEL-02, DEL-04, DEL-05 (Appendix C): valid tours; 2-opt at most nearest neighbour; Held-Karp matches brute force.</summary>
public class TourTests
{
    private static double[,] RandomMatrix(int n, int seed)
    {
        var rng = new Random(seed);
        var pts = Enumerable.Range(0, n).Select(_ => (X: rng.NextDouble() * 1000, Y: rng.NextDouble() * 1000)).ToArray();
        var m = new double[n, n];
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++)
                m[i, j] = Math.Sqrt(Math.Pow(pts[i].X - pts[j].X, 2) + Math.Pow(pts[i].Y - pts[j].Y, 2));
        return m;
    }

    private static double BruteForceBest(double[,] m)
    {
        var n = m.GetLength(0);
        var rest = Enumerable.Range(1, n - 1).ToList();
        var best = double.PositiveInfinity;
        void Permute(List<int> prefix, List<int> remaining)
        {
            if (remaining.Count == 0)
            {
                var tour = new List<int> { 0 }; tour.AddRange(prefix);
                best = Math.Min(best, TourMath.Length(m, tour));
                return;
            }
            for (var i = 0; i < remaining.Count; i++)
            {
                var next = remaining.ToList(); var pick = next[i]; next.RemoveAt(i);
                Permute(prefix.Append(pick).ToList(), next);
            }
        }
        Permute(new List<int>(), rest);
        return best;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(9)]
    public void EveryStrategy_ReturnsAValidTour(int n)
    {
        var m = RandomMatrix(Math.Max(n, 0), 5 + n);
        foreach (var strategy in Enum.GetValues<TourStrategy>())
        {
            var tour = TourPlanner.Plan(m, strategy);
            Assert.True(n == 0 ? tour.Count == 0 : TourMath.IsValidTour(tour, n));
        }
    }

    [Fact]
    public void TwoOpt_IsNeverLongerThanNearestNeighbour_AndHeldKarpNeverLongerThanTwoOpt()
    {
        for (var seed = 1; seed <= 40; seed++)
        {
            var m = RandomMatrix(10, seed);
            var nn = new NearestNeighborTour().Solve(m);
            var two = new TwoOptImprover().Improve(m, nn);
            var exact = new HeldKarpSolver().Solve(m);

            Assert.True(TourMath.IsValidTour(two, 10));
            Assert.True(TourMath.IsValidTour(exact, 10));
            Assert.True(TourMath.Length(m, two) <= TourMath.Length(m, nn) + 1e-9);
            Assert.True(TourMath.Length(m, exact) <= TourMath.Length(m, two) + 1e-9);
        }
    }

    [Fact]
    public void HeldKarp_MatchesBruteForce_OnEightStopsOrFewer()
    {
        for (var seed = 1; seed <= 12; seed++)
        {
            var m = RandomMatrix(8, 100 + seed);   // warehouse + 7 stops
            Assert.Equal(BruteForceBest(m), TourMath.Length(m, new HeldKarpSolver().Solve(m)), 6);
        }
    }

    [Fact]
    public void HeldKarp_TooManyStops_IsRejected_AndPlannerFallsBackToTwoOpt()
    {
        var m = RandomMatrix(15, 3);
        Assert.Throws<ArgumentException>(() => new HeldKarpSolver().Solve(m));
        Assert.True(TourMath.IsValidTour(TourPlanner.Plan(m), 15));
    }

    [Fact]
    public void UnreachableStops_UsePenaltyDistance_AndNeverProduceNaN()
    {
        var m = RandomMatrix(6, 9);
        m[0, 3] = m[3, 0] = double.PositiveInfinity;
        m[2, 4] = m[4, 2] = double.NaN;
        var tour = TourPlanner.Plan(m);
        Assert.True(TourMath.IsValidTour(tour, 6));
        Assert.False(double.IsNaN(TourMath.Length(TourMath.Sanitize(m), tour)));
    }

    [Fact]
    public void NonSquareMatrix_IsRejected()
        => Assert.Throws<ArgumentException>(() => TourPlanner.Plan(new double[2, 3]));

    [Fact]
    public void Planner_AutoOnASmallBatch_FindsTheOptimalTour()
    {
        var m = RandomMatrix(7, 77);
        Assert.Equal(BruteForceBest(m), TourMath.Length(m, TourPlanner.Plan(m)), 6);
    }
}
