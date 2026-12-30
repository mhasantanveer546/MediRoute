using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;

namespace MediRoute.Engine.Reference;

/// <summary>
/// TEMPORARY baseline so the whole system works before your own algorithms exist.
/// Uses the built-in PriorityQueue. It also becomes your reference implementation in the tests
/// (PRD Appendix C: your Dijkstra must return the same distance). Do not use it in benchmarks as "yours".
/// </summary>
public sealed class ReferenceRouter : IRouter, INearestFinder
{
    private readonly double _speed;

    public ReferenceRouter(double speedMetersPerSecond = 8.0) => _speed = speedMetersPerSecond;

    public RouteResult FindPath(Graph graph, int source, int target)
        => Run(graph, source, n => n == target);

    public RouteResult FindNearest(Graph graph, int source, Func<int, bool> isTarget)
        => Run(graph, source, isTarget);

    private RouteResult Run(Graph graph, int source, Func<int, bool> isTarget)
    {
        if (!graph.ContainsNode(source)) return RouteResult.NoRoute;

        var dist = new Dictionary<int, double> { [source] = 0 };
        var prev = new Dictionary<int, int>();
        var done = new HashSet<int>();
        var queue = new PriorityQueue<int, double>();
        queue.Enqueue(source, 0);
        var explored = 0;

        while (queue.TryDequeue(out var u, out var d))
        {
            if (!done.Add(u)) continue;
            explored++;

            if (isTarget(u))
            {
                var path = new List<int> { u };
                while (path[^1] != source) path.Add(prev[path[^1]]);
                path.Reverse();
                return new RouteResult(true, path, d, d / _speed, explored);
            }

            foreach (var e in graph.EdgesOf(u))
            {
                var v = e.Other(u);
                if (done.Contains(v)) continue;
                var w = graph.EffectiveWeight(e);   // blocked roads are skipped, congested ones cost x3
                if (double.IsInfinity(w)) continue;
                var nd = d + w;
                if (!dist.TryGetValue(v, out var old) || nd < old)
                {
                    dist[v] = nd;
                    prev[v] = u;
                    queue.Enqueue(v, nd);
                }
            }
        }
        return RouteResult.NoRoute;
    }
}
