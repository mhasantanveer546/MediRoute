namespace MediRoute.Engine.Optimization;

public enum TourStrategy { AsReceived, NearestNeighbor, TwoOpt, HeldKarp, Auto }

/// <summary>
/// Chooses the tour for a delivery batch (DEL-02, DEL-04, DEL-05). Auto = nearest neighbour, improved by 2-opt, and replaced
/// by the exact Held-Karp tour when the batch is small enough (at most 12 stops). Never returns anything but a valid tour.
/// </summary>
public static class TourPlanner
{
    public static IReadOnlyList<int> Plan(double[,] distances, TourStrategy strategy = TourStrategy.Auto)
    {
        var d = TourMath.Sanitize(distances);
        var n = d.GetLength(0);
        if (n == 0) return Array.Empty<int>();

        var asReceived = Enumerable.Range(0, n).ToList();
        if (strategy == TourStrategy.AsReceived || n < 3) return asReceived;

        var nn = new NearestNeighborTour().Solve(d);
        if (strategy == TourStrategy.NearestNeighbor) return nn;

        var two = new TwoOptImprover().Improve(d, nn);
        if (strategy == TourStrategy.TwoOpt) return two;

        if (n - 1 <= HeldKarpSolver.MaxStops)
        {
            try
            {
                var exact = new HeldKarpSolver().Solve(d);
                if (TourMath.IsValidTour(exact, n) && TourMath.Length(d, exact) <= TourMath.Length(d, two) + 1e-9) return exact;
            }
            catch (ArgumentException) { /* too many stops: keep the 2-opt tour */ }
        }
        return two;
    }
}
