using MediRoute.Engine.Collections;
using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Routing;

/// <summary>
/// ROUTE-02: A* with the Euclidean distance on projected metres as heuristic. It is admissible because every edge is at
/// least as long as the straight line between its end nodes (A-3), and congestion only makes edges longer.
/// Nodes whose cost improves after being settled are re-opened, so the answer stays exact even if a map violates A-3 slightly.
/// </summary>
public sealed class AStarRouter : IRouter
{
    private readonly record struct Item(int Node, double G, double F);

    private sealed class ItemComparer : IComparer<Item>
    {
        public static readonly ItemComparer Instance = new();
        public int Compare(Item a, Item b)
        {
            var c = a.F.CompareTo(b.F);
            if (c != 0) return c;
            c = b.G.CompareTo(a.G);          // prefer deeper nodes on equal F
            return c != 0 ? c : a.Node.CompareTo(b.Node);
        }
    }

    private readonly double _speed;

    public AStarRouter(double speedMetersPerSecond = 8.0)
        => _speed = speedMetersPerSecond > 0 && !double.IsNaN(speedMetersPerSecond) && !double.IsInfinity(speedMetersPerSecond) ? speedMetersPerSecond : 8.0;

    public RouteResult FindPath(Graph graph, int source, int target)
    {
        if (!graph.TryGetNode(source, out _) || !graph.TryGetNode(target, out var goal)) return RouteResult.NoRoute;

        var best = new Dictionary<int, double> { [source] = 0 };
        var prev = new Dictionary<int, int>();
        var heap = new MinHeap<Item>(ItemComparer.Instance);
        heap.Push(new Item(source, 0, Heuristic(graph.GetNode(source), goal)));
        var explored = 0;

        while (heap.TryPop(out var item))
        {
            if (best.TryGetValue(item.Node, out var known) && item.G > known) continue;   // stale entry
            explored++;

            if (item.Node == target)
            {
                var path = new List<int> { target };
                while (path[^1] != source) path.Add(prev[path[^1]]);
                path.Reverse();
                return new RouteResult(true, path, item.G, item.G / _speed, explored);
            }

            foreach (var e in graph.EdgesOf(item.Node))
            {
                var w = graph.EffectiveWeight(e);
                if (double.IsInfinity(w) || double.IsNaN(w)) continue;
                var v = e.Other(item.Node);
                var ng = item.G + w;
                if (!best.TryGetValue(v, out var old) || ng < old)
                {
                    best[v] = ng;
                    prev[v] = item.Node;
                    heap.Push(new Item(v, ng, ng + Heuristic(graph.GetNode(v), goal)));
                }
            }
        }
        return RouteResult.NoRoute;
    }

    private static double Heuristic(Node a, Node b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
