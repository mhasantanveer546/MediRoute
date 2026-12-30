using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Routing;

/// <summary>A path through several waypoints. WaypointIndex[i] is the position in Path where waypoint i is reached.</summary>
public sealed record PlannedPath(
    bool Ok,
    IReadOnlyList<int> Path,
    double Distance,
    double EtaSeconds,
    IReadOnlyList<(int Node, int Index)> Waypoints)
{
    public static PlannedPath Failed { get; } = new(false, Array.Empty<int>(), 0, 0, Array.Empty<(int, int)>());
}

public static class RoutePlanning
{
    /// <summary>Shortest path that starts at <paramref name="start"/> and visits every waypoint in the given order. Fails (Ok = false) if any leg has no route.</summary>
    public static PlannedPath PathThrough(IRouter router, Graph graph, int start, IReadOnlyList<int> waypoints)
    {
        if (!graph.ContainsNode(start)) return PlannedPath.Failed;
        var path = new List<int> { start };
        var marks = new List<(int, int)>();
        double distance = 0, eta = 0;
        var current = start;
        foreach (var w in waypoints)
        {
            if (!graph.ContainsNode(w)) return PlannedPath.Failed;
            if (w != current)
            {
                var leg = router.FindPath(graph, current, w);
                if (!leg.Found) return PlannedPath.Failed;
                for (var i = 1; i < leg.Path.Count; i++) path.Add(leg.Path[i]);
                distance += leg.Distance;
                eta += leg.EtaSeconds;
            }
            marks.Add((w, path.Count - 1));
            current = w;
        }
        return new PlannedPath(true, path, distance, eta, marks);
    }

    public static string EncodeWaypoints(IReadOnlyList<(int Node, int Index)> waypoints)
        => string.Join(",", waypoints.Select(w => $"{w.Node}:{w.Index}"));

    public static List<(int Node, int Index)> DecodeWaypoints(string? text)
    {
        var result = new List<(int, int)>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split(':');
            if (bits.Length == 2 && int.TryParse(bits[0], out var node) && int.TryParse(bits[1], out var index))
                result.Add((node, index));
        }
        return result;
    }

    public static List<int> DecodeNodes(string? text)
    {
        var result = new List<int>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out var id)) result.Add(id);
        return result;
    }
}
