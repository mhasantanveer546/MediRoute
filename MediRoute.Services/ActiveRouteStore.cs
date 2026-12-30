using MediRoute.Engine.Routing;
using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;

namespace MediRoute.Services;

/// <summary>
/// A-9: the server-side record of every moving vehicle's route (table active_routes). A vehicle's position is computed
/// from the simulation clock, never reported by the browser, and survives a restart.
/// None of these methods take the WriteGate: callers that need serialisation already hold it.
/// </summary>
public interface IActiveRouteStore
{
    Task UpsertAsync(string vehicleType, int vehicleId, IReadOnlyList<int> path, IReadOnlyList<(int Node, int Index)> waypoints);
    Task RemoveAsync(string vehicleType, int vehicleId);
    Task RemoveAllAsync();
    Task<List<ActiveRoute>> AllAsync();
    PlaybackState Position(ActiveRoute route);
    IReadOnlyList<int> PathOf(ActiveRoute route);
    double SpeedMetersPerSecond { get; }
}

public sealed class ActiveRouteStore(MediRouteDbContext db, EngineState engine, ISimulationClock clock, SimulationSettings settings) : IActiveRouteStore
{
    public double SpeedMetersPerSecond => settings.VehicleSpeedMetersPerSecond;

    public async Task UpsertAsync(string vehicleType, int vehicleId, IReadOnlyList<int> path, IReadOnlyList<(int Node, int Index)> waypoints)
    {
        if (path.Count == 0) { await RemoveAsync(vehicleType, vehicleId); return; }

        var existing = await db.ActiveRoutes.FirstOrDefaultAsync(r => r.VehicleType == vehicleType && r.VehicleId == vehicleId);
        if (existing is null)
        {
            existing = new ActiveRoute { VehicleType = vehicleType, VehicleId = vehicleId };
            db.ActiveRoutes.Add(existing);
        }
        existing.NodeList = string.Join(",", path);
        existing.WaypointList = RoutePlanning.EncodeWaypoints(waypoints);
        existing.StartTime = clock.Now;
        existing.Speed = settings.VehicleSpeedMetersPerSecond;
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(string vehicleType, int vehicleId)
    {
        var existing = await db.ActiveRoutes.Where(r => r.VehicleType == vehicleType && r.VehicleId == vehicleId).ToListAsync();
        if (existing.Count == 0) return;
        db.ActiveRoutes.RemoveRange(existing);
        await db.SaveChangesAsync();
    }

    public async Task RemoveAllAsync()
    {
        var all = await db.ActiveRoutes.ToListAsync();
        if (all.Count == 0) return;
        db.ActiveRoutes.RemoveRange(all);
        await db.SaveChangesAsync();
    }

    public Task<List<ActiveRoute>> AllAsync() => db.ActiveRoutes.OrderBy(r => r.Id).ToListAsync();

    public IReadOnlyList<int> PathOf(ActiveRoute route) => RoutePlanning.DecodeNodes(route.NodeList);

    /// <summary>Distance travelled = simulated seconds since the route started x speed. A start time in the future (clock restarted) counts as zero.</summary>
    public PlaybackState Position(ActiveRoute route)
    {
        var elapsed = Math.Max(0, (clock.Now - route.StartTime).TotalSeconds);
        var speed = route.Speed > 0 ? route.Speed : settings.VehicleSpeedMetersPerSecond;
        return RoutePlayback.At(engine.Graph, PathOf(route), elapsed * speed);
    }
}
