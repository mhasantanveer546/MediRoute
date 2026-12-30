using MediRoute.Engine.Benchmarks;
using MediRoute.Engine.Graphs;

namespace MediRoute.Tests;

/// <summary>Shared helpers: seeded maps and an independent Bellman-Ford oracle (PRD Appendix C: "equals Bellman-Ford").</summary>
internal static class TestSupport
{
    public static Graph Grid(int w, int h, int seed = 1) => SyntheticGraph.Grid(w, h, seed);

    public static double BellmanFord(Graph g, int source, int target)
    {
        var dist = g.Nodes.ToDictionary(n => n.Id, _ => double.PositiveInfinity);
        dist[source] = 0;
        for (var round = 0; round < g.NodeCount; round++)
        {
            var changed = false;
            foreach (var e in g.Edges)
            {
                var w = g.EffectiveWeight(e);
                if (double.IsInfinity(w)) continue;
                if (dist[e.From] + w < dist[e.To]) { dist[e.To] = dist[e.From] + w; changed = true; }
                if (dist[e.To] + w < dist[e.From]) { dist[e.From] = dist[e.To] + w; changed = true; }
            }
            if (!changed) break;
        }
        return dist[target];
    }

    public static Graph Line(params double[] lengths)
    {
        var g = new Graph();
        double x = 0;
        g.AddNode(new Node(0, 0, 0, NodeType.Junction, null, 0, 0));
        for (var i = 0; i < lengths.Length; i++)
        {
            x += lengths[i];
            g.AddNode(new Node(i + 1, x, 0, NodeType.Junction, null, 0, x / 111_320.0));
            g.AddEdge(new Edge(i, i, i + 1, lengths[i]));
        }
        return g;
    }
}
