using MediRoute.Engine.Collections;
using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Routing;

/// <summary>
/// ROUTE-01 and DISP-02: Dijkstra with the custom MinHeap (lazy deletion), O((V+E) log V).
/// Uses the effective edge weight, so blocked roads are skipped and congested roads cost three times as much (MAP-05).
/// Never throws for bad input: unknown nodes, unreachable targets and an empty graph all give <see cref="RouteResult.NoRoute"/> (ROUTE-05).
/// </summary>
public sealed class DijkstraRouter : IRouter, INearestFinder
{
    internal readonly record struct Item(int Node, double Dist);

    internal sealed class ItemComparer : IComparer<Item>
    {
        public static readonly ItemComparer Instance = new();
        public int Compare(Item a, Item b)
        {
            var c = a.Dist.CompareTo(b.Dist);
            return c != 0 ? c : a.Node.CompareTo(b.Node);   // ties: lower node id first, so results are deterministic
        }
    }

    private readonly double _speed;

    public DijkstraRouter(double speedMetersPerSecond = 8.0)
        => _speed = speedMetersPerSecond > 0 && !double.IsNaN(speedMetersPerSecond) && !double.IsInfinity(speedMetersPerSecond) ? speedMetersPerSecond : 8.0;

    public double SpeedMetersPerSecond => _speed;

    public RouteResult FindPath(Graph graph, int source, int target)
    {
        if (!graph.ContainsNode(source) || !graph.ContainsNode(target)) return RouteResult.NoRoute;
        return Run(graph, source, n => n == target);
    }

    public RouteResult FindNearest(Graph graph, int source, Func<int, bool> isTarget)
    {
        if (!graph.ContainsNode(source)) return RouteResult.NoRoute;
        return Run(graph, source, isTarget);
    }

    /// <summary>
    /// One Dijkstra from the source that stops as soon as every wanted node has been settled.
    /// Returns the road distance of each reachable wanted node (unreachable nodes are missing from the result).
    /// Used to build the delivery distance matrix.
    /// </summary>
    public static Dictionary<int, double> DistancesTo(Graph graph, int source, IReadOnlyCollection<int> targets)
    {
        var result = new Dictionary<int, double>();
        if (!graph.ContainsNode(source) || targets.Count == 0) return result;

        var remaining = new HashSet<int>(targets.Where(graph.ContainsNode));
        var dist = new Dictionary<int, double> { [source] = 0 };
        var settled = new HashSet<int>();
        var heap = new MinHeap<Item>(ItemComparer.Instance);
        heap.Push(new Item(source, 0));

        while (remaining.Count > 0 && heap.TryPop(out var item))
        {
            if (!settled.Add(item.Node)) continue;
            if (remaining.Remove(item.Node)) result[item.Node] = item.Dist;
            Relax(graph, item, dist, settled, null, heap);
        }
        return result;
    }

    private RouteResult Run(Graph graph, int source, Func<int, bool> isTarget)
    {
        var dist = new Dictionary<int, double> { [source] = 0 };
        var prev = new Dictionary<int, int>();
        var settled = new HashSet<int>();
        var heap = new MinHeap<Item>(ItemComparer.Instance);
        heap.Push(new Item(source, 0));
        var explored = 0;

        while (heap.TryPop(out var item))
        {
            if (!settled.Add(item.Node)) continue;   // stale queue entry
            explored++;

            if (isTarget(item.Node))
                return Build(source, item.Node, item.Dist, prev, explored);

            Relax(graph, item, dist, settled, prev, heap);
        }
        return RouteResult.NoRoute;
    }

    private static void Relax(Graph graph, Item item, Dictionary<int, double> dist, HashSet<int> settled,
        Dictionary<int, int>? prev, MinHeap<Item> heap)
    {
        foreach (var e in graph.EdgesOf(item.Node))
        {
            var w = graph.EffectiveWeight(e);
            if (double.IsInfinity(w) || double.IsNaN(w)) continue;   // blocked road
            var v = e.Other(item.Node);
            if (settled.Contains(v)) continue;
            var nd = item.Dist + w;
            if (!dist.TryGetValue(v, out var old) || nd < old)
            {
                dist[v] = nd;
                if (prev is not null) prev[v] = item.Node;
                heap.Push(new Item(v, nd));
            }
        }
    }

    private RouteResult Build(int source, int end, double distance, Dictionary<int, int> prev, int explored)
    {
        var path = new List<int> { end };
        while (path[^1] != source) path.Add(prev[path[^1]]);
        path.Reverse();
        return new RouteResult(true, path, distance, distance / _speed, explored);
    }
}
