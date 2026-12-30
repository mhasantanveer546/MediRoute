namespace MediRoute.Engine.Optimization;

/// <summary>
/// DEL-04: 2-opt local search. Repeatedly reverses a segment of the tour when that shortens it, until no reversal helps.
/// Index 0 (the warehouse) stays first. The result is never longer than the input tour. O(n^2) per pass.
/// </summary>
public sealed class TwoOptImprover
{
    private const double Epsilon = 1e-9;

    /// <param name="maxPasses">Safety limit on full passes (a pass that improves nothing ends the search earlier).</param>
    public IReadOnlyList<int> Improve(double[,] distances, IReadOnlyList<int> tour, int maxPasses = 1000)
    {
        var d = TourMath.Sanitize(distances);
        var n = d.GetLength(0);
        if (!TourMath.IsValidTour(tour, n)) throw new ArgumentException("The tour must visit every stop exactly once, starting at index 0.", nameof(tour));
        var t = tour.ToArray();
        if (n < 4) return t;

        var improved = true;
        var passes = 0;
        while (improved && passes++ < maxPasses)
        {
            improved = false;
            for (var i = 1; i < n - 1; i++)
            {
                for (var j = i + 1; j < n; j++)
                {
                    var a = t[i - 1]; var b = t[i];
                    var c = t[j];     var e = t[(j + 1) % n];
                    var delta = d[a, c] + d[b, e] - d[a, b] - d[c, e];
                    if (delta < -Epsilon)
                    {
                        Array.Reverse(t, i, j - i + 1);
                        improved = true;
                    }
                }
            }
        }
        return t;
    }
}
