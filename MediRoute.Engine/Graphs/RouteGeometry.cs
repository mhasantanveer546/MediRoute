namespace MediRoute.Engine.Graphs;

/// <summary>Turns a node path into [lon, lat] points that follow the road shapes (for drawing on the map). Unknown nodes are skipped.</summary>
public static class RouteGeometry
{
    public static List<double[]> ToLonLat(Graph graph, IReadOnlyList<int> path)
    {
        var result = new List<double[]>();
        var prev = -1;
        foreach (var id in path)
        {
            if (!graph.TryGetNode(id, out var n)) continue;
            if (prev >= 0)
            {
                var edge = graph.FindEdge(prev, id);
                if (edge?.Points is { Count: > 0 } pts)
                    result.AddRange((edge.From == prev ? pts : pts.Reverse()).Where(p => p.Length >= 2));
            }
            result.Add(new[] { n.Lon, n.Lat });
            prev = id;
        }
        return result;
    }
}
