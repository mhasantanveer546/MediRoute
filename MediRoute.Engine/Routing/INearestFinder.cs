using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Routing;

/// <summary>
/// One Dijkstra from a source that stops at the first node satisfying a predicate (DISP-02, DEL-01, DISP-04).
/// The returned path runs source -> found node. Roads are two-way (A-2), so reverse it for the opposite direction.
/// </summary>
public interface INearestFinder
{
    RouteResult FindNearest(Graph graph, int source, Func<int, bool> isTarget);
}
