using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Routing;

/// <summary>Strategy interface for shortest-path algorithms (Dijkstra, A*).</summary>
public interface IRouter
{
    RouteResult FindPath(Graph graph, int source, int target);
}
