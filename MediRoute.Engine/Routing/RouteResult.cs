namespace MediRoute.Engine.Routing;

/// <summary>ROUTE-03: ordered node list, distance, ETA. Found = false means no route (ROUTE-05).</summary>
public sealed record RouteResult(
    bool Found,
    IReadOnlyList<int> Path,
    double Distance,
    double EtaSeconds,
    int NodesExplored)
{
    public static RouteResult NoRoute { get; } = new(false, Array.Empty<int>(), 0, 0, 0);
}
