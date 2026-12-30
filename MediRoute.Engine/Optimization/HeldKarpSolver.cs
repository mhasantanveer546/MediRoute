namespace MediRoute.Engine.Optimization;

/// <summary>
/// DEL-05 (P1): exact optimal closed tour by dynamic programming over subsets, O(n^2 * 2^n).
/// Index 0 is the start; up to <see cref="MaxStops"/> other stops (A-8). More stops throw ArgumentException (callers use 2-opt then).
/// </summary>
public sealed class HeldKarpSolver : ITourSolver
{
    public const int MaxStops = 12;

    public IReadOnlyList<int> Solve(double[,] distances)
    {
        var d = TourMath.Sanitize(distances);
        var total = d.GetLength(0);
        if (total == 0) return Array.Empty<int>();
        var m = total - 1;   // stops other than the start
        if (m > MaxStops) throw new ArgumentException($"Held-Karp supports at most {MaxStops} stops.", nameof(distances));
        if (m == 0) return new[] { 0 };

        var full = 1 << m;
        var dp = new double[full, m];
        var parent = new sbyte[full, m];
        for (var s = 0; s < full; s++)
            for (var j = 0; j < m; j++) { dp[s, j] = double.PositiveInfinity; parent[s, j] = -1; }
        for (var j = 0; j < m; j++) dp[1 << j, j] = d[0, j + 1];

        for (var s = 1; s < full; s++)
        {
            for (var j = 0; j < m; j++)
            {
                if ((s & (1 << j)) == 0) continue;
                var cur = dp[s, j];
                if (double.IsPositiveInfinity(cur)) continue;
                for (var k = 0; k < m; k++)
                {
                    if ((s & (1 << k)) != 0) continue;
                    var ns = s | (1 << k);
                    var cand = cur + d[j + 1, k + 1];
                    if (cand < dp[ns, k]) { dp[ns, k] = cand; parent[ns, k] = (sbyte)j; }
                }
            }
        }

        var last = 0;
        var best = double.PositiveInfinity;
        for (var j = 0; j < m; j++)
        {
            var cand = dp[full - 1, j] + d[j + 1, 0];
            if (cand < best) { best = cand; last = j; }
        }

        var order = new List<int>(total);
        var mask = full - 1;
        var node = last;
        while (node != -1)
        {
            order.Add(node + 1);
            var p = parent[mask, node];
            mask &= ~(1 << node);
            node = p;
        }
        order.Add(0);
        order.Reverse();
        return order;
    }
}
