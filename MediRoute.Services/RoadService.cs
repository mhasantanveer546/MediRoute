using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;
using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using IRouter = MediRoute.Engine.Routing.IRouter;

namespace MediRoute.Services;

/// <summary>MAP-05 and ROUTE-04: block or congest roads (both directions, A-10) and re-route vehicles whose route is affected.</summary>
public interface IRoadService
{
    Task LoadFromDatabaseAsync();
    Task<IReadOnlyList<RoadRow>> GetNonOpenAsync();
    Task<RoadChangeResult> SetStatusAsync(string? userName, int edgeId, EdgeStatus status);
}

public sealed class RoadService(
    MediRouteDbContext db, EngineState engine, IRouter router, IActiveRouteStore routes,
    IAuditService audit, ILogger<RoadService> log) : IRoadService
{
    /// <summary>Copies the saved road state into the in-memory graph (startup and after a failure).</summary>
    public async Task LoadFromDatabaseAsync()
    {
        var rows = await db.EdgeStates.AsNoTracking().ToListAsync();
        engine.Graph.ReplaceEdgeStates(rows.Select(r => new KeyValuePair<int, EdgeStatus>(r.EdgeId, r.Status)));
    }

    public Task<IReadOnlyList<RoadRow>> GetNonOpenAsync()
    {
        var result = new List<RoadRow>();
        foreach (var (id, status) in engine.Graph.EdgeStates.OrderBy(kv => kv.Key))
            if (engine.Graph.TryGetEdge(id, out var edge))
                result.Add(new RoadRow(id, edge.Name, status.ToString()));
        return Task.FromResult<IReadOnlyList<RoadRow>>(result);
    }

    public async Task<RoadChangeResult> SetStatusAsync(string? userName, int edgeId, EdgeStatus status)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentException("Unknown road status.");
        if (!engine.Graph.TryGetEdge(edgeId, out var edge)) throw new ArgumentException("That road does not exist on the map.");

        await engine.WriteGate.WaitAsync();
        try
        {
            // 1. validate and work out where every vehicle is, using the OLD weights (A-11: validate in memory first)
            var affected = new List<(ActiveRoute Route, IReadOnlyList<int> Path, PlaybackState State)>();
            if (status != EdgeStatus.Open)
            {
                foreach (var route in await routes.AllAsync())
                {
                    var path = routes.PathOf(route);
                    var state = routes.Position(route);
                    if (state.Finished) continue;
                    if (UsesEdgeAhead(engine.Graph, path, state.LastNodeIndex, edgeId)) affected.Add((route, path, state));
                }
            }

            // 2. commit the database transaction
            var row = await db.EdgeStates.FirstOrDefaultAsync(r => r.EdgeId == edgeId);
            if (status == EdgeStatus.Open)
            {
                if (row is not null) db.EdgeStates.Remove(row);
            }
            else if (row is null) db.EdgeStates.Add(new EdgeState { EdgeId = edgeId, Status = status });
            else row.Status = status;
            await db.SaveChangesAsync();

            // 3. then update memory; if that fails rebuild it from the database (the database is the source of truth)
            try { engine.Graph.SetEdgeStatus(edgeId, status); }
            catch (Exception ex)
            {
                log.LogError(ex, "Could not apply the road change in memory; rebuilding from the database.");
                await LoadFromDatabaseAsync();
            }

            // 4. re-route vehicles from the node they have reached (ROUTE-04, A-9)
            int rerouted = 0, stuck = 0;
            foreach (var (route, path, state) in affected)
            {
                var waypoints = RoutePlanning.DecodeWaypoints(route.WaypointList);
                var remaining = waypoints.Where(w => w.Index > state.LastNodeIndex).Select(w => w.Node).ToList();
                if (remaining.Count == 0) remaining.Add(path[^1]);

                var from = path[Math.Min(state.LastNodeIndex, path.Count - 1)];
                var planned = RoutePlanning.PathThrough(router, engine.Graph, from, remaining);
                if (!planned.Ok)
                {
                    stuck++;   // no way round: the vehicle keeps its old route and the dispatcher is told
                    continue;
                }
                await routes.UpsertAsync(route.VehicleType, route.VehicleId, planned.Path, planned.Waypoints);
                rerouted++;
            }

            await audit.LogAsync(userName, "Road " + status, $"edge {edgeId}{(string.IsNullOrWhiteSpace(edge.Name) ? "" : " (" + edge.Name + ")")}; rerouted {rerouted}, stuck {stuck}");
            return new RoadChangeResult(edgeId, status.ToString(), rerouted, stuck);
        }
        finally
        {
            engine.WriteGate.Release();
        }
    }

    private static bool UsesEdgeAhead(Graph graph, IReadOnlyList<int> path, int fromIndex, int edgeId)
    {
        for (var i = Math.Max(0, fromIndex); i + 1 < path.Count; i++)
        {
            if (!graph.ContainsNode(path[i])) continue;
            foreach (var e in graph.EdgesOf(path[i]))
                if (e.Id == edgeId && e.Other(path[i]) == path[i + 1]) return true;
        }
        return false;
    }
}
