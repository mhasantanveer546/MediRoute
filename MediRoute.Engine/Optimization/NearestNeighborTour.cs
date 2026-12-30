namespace MediRoute.Engine.Optimization;

/// <summary>DEL-02: nearest-neighbour closed tour starting at index 0 (the warehouse). O(n^2). Ties go to the lower index.</summary>
public sealed class NearestNeighborTour : ITourSolver
{
    public IReadOnlyList<int> Solve(double[,] distances)
    {
        var d = TourMath.Sanitize(distances);
        var n = d.GetLength(0);
        if (n == 0) return Array.Empty<int>();

        var tour = new List<int>(n) { 0 };
        var visited = new bool[n];
        visited[0] = true;
        var current = 0;
        for (var step = 1; step < n; step++)
        {
            var next = -1;
            var best = double.MaxValue;
            for (var j = 0; j < n; j++)
            {
                if (visited[j]) continue;
                if (next == -1 || d[current, j] < best) { best = d[current, j]; next = j; }
            }
            visited[next] = true;
            tour.Add(next);
            current = next;
        }
        return tour;
    }
}
