namespace MediRoute.Engine.Optimization;

/// <summary>Shared helpers for the tour solvers. Distances that are not finite (unreachable pairs) are replaced by a large penalty so no solver can produce NaN.</summary>
public static class TourMath
{
    /// <summary>Stand-in for "no road between these stops": large, but small enough that sums stay finite.</summary>
    public const double Penalty = 1e9;

    public static double[,] Sanitize(double[,] distances)
    {
        ArgumentNullException.ThrowIfNull(distances);
        var n = distances.GetLength(0);
        if (distances.GetLength(1) != n) throw new ArgumentException("The distance matrix must be square.", nameof(distances));
        var copy = new double[n, n];
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++)
            {
                var d = distances[i, j];
                copy[i, j] = i == j ? 0 : (double.IsNaN(d) || double.IsInfinity(d) || d < 0 ? Penalty : d);
            }
        return copy;
    }

    /// <summary>Length of the closed tour (including the way back to the first stop).</summary>
    public static double Length(double[,] distances, IReadOnlyList<int> tour)
    {
        if (tour.Count < 2) return 0;
        double total = 0;
        for (var i = 0; i < tour.Count; i++)
            total += distances[tour[i], tour[(i + 1) % tour.Count]];
        return total;
    }

    public static bool IsValidTour(IReadOnlyList<int> tour, int n)
    {
        if (tour.Count != n) return false;
        var seen = new bool[n];
        foreach (var t in tour)
        {
            if (t < 0 || t >= n || seen[t]) return false;
            seen[t] = true;
        }
        return n == 0 || tour[0] == 0;
    }
}
