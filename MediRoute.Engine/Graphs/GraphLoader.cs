using System.Text.Json;

namespace MediRoute.Engine.Graphs;

/// <summary>What the loader had to fix or skip. Logged at startup; the app keeps running.</summary>
public sealed record GraphLoadReport(
    int SkippedNodes,
    int SkippedEdges,
    int RepairedEdgeLengths,
    IReadOnlyList<string> Warnings);

/// <summary>MAP-02: loads nodes.json and edges.json defensively (bad rows are skipped or repaired and reported, never fatal).</summary>
public static class GraphLoader
{
    internal sealed record NodeDto(int Id, double X, double Y, string? Type, string? Name, double Lat, double Lon);
    internal sealed record EdgeDto(int Id, int From, int To, double Distance, string? Name, List<double[]>? Points);

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static Graph LoadFromFiles(string nodesPath, string edgesPath)
        => LoadWithReport(File.ReadAllText(nodesPath), File.ReadAllText(edgesPath)).Graph;

    public static Graph LoadFromJson(string nodesJson, string edgesJson)
        => LoadWithReport(nodesJson, edgesJson).Graph;

    public static (Graph Graph, GraphLoadReport Report) LoadFilesWithReport(string nodesPath, string edgesPath)
        => LoadWithReport(File.ReadAllText(nodesPath), File.ReadAllText(edgesPath));

    /// <summary>
    /// Duplicate ids and edges that point at unknown nodes are skipped. An edge shorter than the straight line between its end
    /// nodes (or with an invalid length) is lengthened to the straight line, which is exactly what A-3 requires.
    /// Malformed JSON still throws InvalidDataException with a clear message: the map files are required for the app to work.
    /// </summary>
    public static (Graph Graph, GraphLoadReport Report) LoadWithReport(string nodesJson, string edgesJson)
    {
        List<NodeDto>? nodes;
        List<EdgeDto>? edges;
        try
        {
            nodes = JsonSerializer.Deserialize<List<NodeDto>>(nodesJson, Options);
            edges = JsonSerializer.Deserialize<List<EdgeDto>>(edgesJson, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("nodes.json or edges.json is not valid JSON: " + ex.Message, ex);
        }
        if (nodes is null) throw new InvalidDataException("nodes.json is empty");
        if (edges is null) throw new InvalidDataException("edges.json is empty");

        var warnings = new List<string>();
        int skippedNodes = 0, skippedEdges = 0, repaired = 0;
        var graph = new Graph();

        foreach (var n in nodes)
        {
            if (double.IsNaN(n.X) || double.IsNaN(n.Y) || double.IsInfinity(n.X) || double.IsInfinity(n.Y))
            {
                skippedNodes++;
                warnings.Add($"Node {n.Id} skipped: invalid coordinates.");
                continue;
            }
            var type = Enum.TryParse<NodeType>(n.Type, ignoreCase: true, out var t) ? t : NodeType.Junction;
            try { graph.AddNode(new Node(n.Id, n.X, n.Y, type, n.Name, n.Lat, n.Lon)); }
            catch (ArgumentException)
            {
                skippedNodes++;
                warnings.Add($"Node {n.Id} skipped: duplicate id.");
            }
        }

        foreach (var e in edges)
        {
            if (!graph.TryGetNode(e.From, out var a) || !graph.TryGetNode(e.To, out var b))
            {
                skippedEdges++;
                warnings.Add($"Edge {e.Id} skipped: unknown node.");
                continue;
            }
            var length = e.Distance;
            var straight = GraphValidator.StraightLine(a, b);
            if (double.IsNaN(length) || double.IsInfinity(length) || length < 0 || length + GraphValidator.ToleranceMeters < straight)
            {
                length = straight;
                repaired++;
            }
            try { graph.AddEdge(new Edge(e.Id, e.From, e.To, length, e.Name, e.Points)); }
            catch (ArgumentException)
            {
                skippedEdges++;
                warnings.Add($"Edge {e.Id} skipped: duplicate id.");
            }
        }

        if (repaired > 0) warnings.Add($"{repaired} edge length(s) were shorter than the straight line and were lengthened (A-3).");
        return (graph, new GraphLoadReport(skippedNodes, skippedEdges, repaired, warnings));
    }
}
