using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;

namespace MediRoute.Engine.Spatial;

public sealed record NearestRoadResult(RouteResult Route, Node? Target, int CandidatesChecked);

public static class SpatialQueries
{
    /// <summary>
    /// SPATIAL-01 + SPATIAL-03: the node that satisfies <paramref name="predicate"/> and is nearest by ROAD distance, exactly.
    /// Candidates come from the KD-tree in increasing straight-line distance; the road distance is computed for each one with
    /// <paramref name="router"/>; the search stops once the next candidate's straight-line distance exceeds the best road distance
    /// found, because every road is at least as long as the straight line (A-3, and blocked or congested roads only make it longer).
    /// The predicate is evaluated lazily (for example "has free beds" at the moment of the query).
    /// </summary>
    public static NearestRoadResult NearestByRoad(
        Graph graph, KdTree tree, IRouter router, int sourceNode, Func<Node, bool>? predicate = null, int maxCandidates = 500)
    {
        if (!graph.TryGetNode(sourceNode, out var src)) return new NearestRoadResult(RouteResult.NoRoute, null, 0);

        RouteResult best = RouteResult.NoRoute;
        Node? bestNode = null;
        var checkedCount = 0;

        foreach (var candidate in tree.NearestFirstXY(src.X, src.Y, predicate))
        {
            var dx = candidate.X - src.X; var dy = candidate.Y - src.Y;
            var straight = Math.Sqrt(dx * dx + dy * dy);
            if (bestNode is not null && straight > best.Distance) break;   // nobody further away can be nearer by road
            if (checkedCount++ >= maxCandidates) break;

            var route = router.FindPath(graph, sourceNode, candidate.Id);
            if (!route.Found) continue;
            if (bestNode is null || route.Distance < best.Distance || (route.Distance == best.Distance && candidate.Id < bestNode.Id))
            {
                best = route;
                bestNode = candidate;
            }
        }
        return new NearestRoadResult(best, bestNode, checkedCount);
    }
}
