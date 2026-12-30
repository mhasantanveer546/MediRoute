namespace MediRoute.Engine.Graphs;

/// <summary>Result of checking a loaded map (MAP-02).</summary>
public sealed record GraphValidationReport(
    int NodeCount,
    int EdgeCount,
    int ComponentCount,
    IReadOnlyList<int> IsolatedNodeIds,
    IReadOnlyList<int> ShortEdgeIds,
    IReadOnlyList<string> Problems)
{
    public bool IsHealthy => ShortEdgeIds.Count == 0 && IsolatedNodeIds.Count == 0 && Problems.Count == 0;
}

/// <summary>
/// MAP-02: validates that every edge is at least as long as the straight line between its end nodes (A-3, so Euclidean
/// A* stays admissible) and that the map is connected. Pure function: it never throws on bad data, it reports it.
/// </summary>
public static class GraphValidator
{
    /// <summary>Rounding noise allowed when comparing lengths, in metres.</summary>
    public const double ToleranceMeters = 0.5;

    public static GraphValidationReport Validate(Graph graph)
    {
        var problems = new List<string>();
        var shortEdges = new List<int>();

        foreach (var e in graph.Edges)
        {
            if (double.IsNaN(e.Distance) || double.IsInfinity(e.Distance) || e.Distance < 0)
            {
                problems.Add($"Edge {e.Id} has an invalid length.");
                shortEdges.Add(e.Id);
                continue;
            }
            var a = graph.GetNode(e.From);
            var b = graph.GetNode(e.To);
            if (e.Distance + ToleranceMeters < StraightLine(a, b)) shortEdges.Add(e.Id);
        }
        shortEdges.Sort();

        var isolated = graph.FindIsolatedNodes();
        var components = graph.NodeCount == 0 ? 0 : graph.ConnectedComponents().Count;
        if (graph.NodeCount == 0) problems.Add("The map has no nodes.");
        if (shortEdges.Count > 0) problems.Add($"{shortEdges.Count} edge(s) are shorter than the straight line between their nodes.");
        if (isolated.Count > 0) problems.Add($"{isolated.Count} node(s) are not connected to the main road network.");

        return new GraphValidationReport(graph.NodeCount, graph.EdgeCount, components, isolated, shortEdges, problems);
    }

    public static double StraightLine(Node a, Node b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
