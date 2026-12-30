namespace MediRoute.Engine.Graphs;

public enum EdgeStatus { Open, Blocked, Congested }

/// <summary>
/// Undirected road segment. Distance is in metres (A-2, A-3).
/// Name and Points are for drawing only; Points are [lon, lat] pairs between the end nodes, in From-to-To order.
/// </summary>
public sealed record Edge(int Id, int From, int To, double Distance, string? Name = null, IReadOnlyList<double[]>? Points = null)
{
    public int Other(int nodeId) => nodeId == From ? To : From;
}
