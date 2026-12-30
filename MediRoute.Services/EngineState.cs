using MediRoute.Engine.Graphs;
using MediRoute.Engine.Spatial;

namespace MediRoute.Services;

/// <summary>
/// A5 / concurrency: in-memory engine state (singleton). The graph topology is immutable; edge state lives inside the graph.
/// WriteGate serialises operations that must not interleave (ambulance assignment, stock allocation, dispatch, road changes).
/// SemaphoreSlim is not re-entrant: code that already holds the gate must never call a method that waits for it again.
/// </summary>
public sealed class EngineState(Graph graph)
{
    public Graph Graph { get; } = graph;
    public object Lock { get; } = new();
    public SemaphoreSlim WriteGate { get; } = new(1, 1);

    public Node? Warehouse => Graph.Nodes.Where(n => n.Type == NodeType.Warehouse).OrderBy(n => n.Id).FirstOrDefault();

    /// <summary>The warehouse, or the first node of the map when none is marked (a map without a warehouse still works).</summary>
    public int WarehouseNodeId => Warehouse?.Id ?? Graph.Nodes.OrderBy(n => n.Id).Select(n => n.Id).FirstOrDefault();

    /// <summary>
    /// Coordinates of a node, or (0, 0) if the node no longer exists (for example the map was replaced but the
    /// database was not reset). Pages stay up instead of crashing.
    /// </summary>
    public (double Lat, double Lon) LatLon(int nodeId)
        => Graph.TryGetNode(nodeId, out var node) ? (node.Lat, node.Lon) : (0, 0);
}

/// <summary>Spatial indexes built once from the map (MAP-04, SPATIAL-01..03).</summary>
public sealed class SpatialContext
{
    public SpatialContext(Graph graph)
    {
        All = new KdTree(graph.Nodes);
        Hospitals = new KdTree(graph.Nodes.Where(n => n.Type == NodeType.Hospital));
        Snapper = new RoadSnapper(graph, All);
    }

    public KdTree All { get; }
    public KdTree Hospitals { get; }
    public RoadSnapper Snapper { get; }
}
