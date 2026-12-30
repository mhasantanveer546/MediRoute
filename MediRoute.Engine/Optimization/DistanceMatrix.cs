using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;

namespace MediRoute.Engine.Optimization;

/// <summary>Road-distance matrix between a list of nodes (DEL-02): one Dijkstra per node, stopping when all wanted nodes are settled.</summary>
public static class DistanceMatrix
{
    /// <summary>Entry [i, j] is the road distance in metres from nodes[i] to nodes[j]; <see cref="TourMath.Penalty"/> when unreachable. Symmetric (A-2).</summary>
    public static double[,] Build(Graph graph, IReadOnlyList<int> nodes)
    {
        var n = nodes.Count;
        var m = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            var wanted = nodes.Where((_, j) => j != i).Distinct().ToList();
            var found = DijkstraRouter.DistancesTo(graph, nodes[i], wanted);
            for (var j = 0; j < n; j++)
            {
                if (i == j || nodes[i] == nodes[j]) { m[i, j] = 0; continue; }
                m[i, j] = found.TryGetValue(nodes[j], out var d) ? d : TourMath.Penalty;
            }
        }
        for (var i = 0; i < n; i++)                 // make it exactly symmetric
            for (var j = i + 1; j < n; j++)
            {
                var v = Math.Min(m[i, j], m[j, i]);
                m[i, j] = v; m[j, i] = v;
            }
        return m;
    }
}
