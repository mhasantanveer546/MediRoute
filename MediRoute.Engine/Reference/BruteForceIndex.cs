using MediRoute.Engine.Graphs;
using MediRoute.Engine.Spatial;

namespace MediRoute.Engine.Reference;

/// <summary>TEMPORARY baseline for KdTree and the test oracle for MAP-04 ("KD-tree nearest equals brute force").</summary>
public sealed class BruteForceIndex(Graph graph) : ISpatialIndex
{
    public Node Nearest(double lat, double lon)
    {
        var cos = Math.Cos(lat * Math.PI / 180.0);
        Node? best = null;
        var bestD = double.MaxValue;
        foreach (var n in graph.Nodes)
        {
            var dy = n.Lat - lat;
            var dx = (n.Lon - lon) * cos;
            var d = dx * dx + dy * dy;
            if (d < bestD || (d == bestD && best is not null && n.Id < best.Id)) { bestD = d; best = n; }
        }
        return best ?? throw new InvalidOperationException("The graph has no nodes.");
    }
}
