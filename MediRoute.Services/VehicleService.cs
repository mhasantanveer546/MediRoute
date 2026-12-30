using MediRoute.Engine.Routing;
using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;

namespace MediRoute.Services;

/// <summary>MAP-06: where every vehicle is right now, for the dispatcher, the rider and the customer (A-9).</summary>
public interface IVehicleService
{
    Task<VehicleFeed> GetAllAsync();
    Task<VehicleFeed> GetForRiderUserAsync(int userId);
    Task<OrderTracking?> GetOrderTrackingAsync(int customerId, int orderId);
    double SimulationSpeed { get; }
    void SetSimulationSpeed(double speed);
}

public sealed class VehicleService(MediRouteDbContext db, IActiveRouteStore routes, ISimulationClock clock, EngineState engine) : IVehicleService
{
    public double SimulationSpeed => clock.Speed;

    public void SetSimulationSpeed(double speed)
    {
        if (!Rules.SimulationSpeeds.Contains(speed))
            throw new ArgumentException("Simulation speed must be 1, 5 or 10.");
        clock.SetSpeed(speed);
    }

    private VehicleFeed Feed(IEnumerable<VehicleSnapshot> vehicles)
        => new(clock.Speed, clock.Now, vehicles.ToList());

    public async Task<VehicleFeed> GetAllAsync()
    {
        var all = await routes.AllAsync();
        return Feed(await SnapshotsAsync(all));
    }

    public async Task<VehicleFeed> GetForRiderUserAsync(int userId)
    {
        var rider = await db.Riders.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId);
        if (rider is null) return Feed(Array.Empty<VehicleSnapshot>());
        var all = await routes.AllAsync();
        var mine = all.Where(r => r.VehicleType == "Rider" && r.VehicleId == rider.Id).ToList();
        return Feed(await SnapshotsAsync(mine));
    }

    public async Task<OrderTracking?> GetOrderTrackingAsync(int customerId, int orderId)
    {
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId);
        if (order is null) return null;

        var empty = Feed(Array.Empty<VehicleSnapshot>());
        if (order.Status != OrderStatus.OutForDelivery || order.RiderId is null)
            return new OrderTracking(order.Id, order.Status.ToString(), false, null,
                order.Status switch
                {
                    OrderStatus.Placed => "Waiting for a rider.",
                    OrderStatus.Assigned => "A rider has been assigned and will leave soon.",
                    OrderStatus.Delivered => "Delivered.",
                    OrderStatus.Failed => "Delivery failed: " + (order.FailureReason ?? "no reason given") + ".",
                    OrderStatus.Cancelled => "Cancelled.",
                    _ => ""
                }, empty);

        var route = (await routes.AllAsync()).FirstOrDefault(r => r.VehicleType == "Rider" && r.VehicleId == order.RiderId);
        if (route is null) return new OrderTracking(order.Id, order.Status.ToString(), false, null, "The rider is on the way.", empty);

        var snapshots = await SnapshotsAsync(new[] { route });
        var state = routes.Position(route);
        var waypoints = RoutePlanning.DecodeWaypoints(route.WaypointList);
        var path = routes.PathOf(route);

        double? eta = null;
        foreach (var (node, index) in waypoints)
        {
            if (node != order.DeliveryNodeId || index < state.LastNodeIndex) continue;
            var total = RoutePlayback.DistanceToIndex(engine.Graph, path, index);
            var remaining = Math.Max(0, total - state.TravelledMeters);
            eta = remaining / (route.Speed > 0 ? route.Speed : routes.SpeedMetersPerSecond);
            break;
        }
        var message = eta is null ? "The rider is on the way." : eta < 30 ? "The rider is almost here." : "The rider is on the way.";
        return new OrderTracking(order.Id, order.Status.ToString(), true, eta, message, Feed(snapshots));
    }

    private async Task<List<VehicleSnapshot>> SnapshotsAsync(IReadOnlyList<ActiveRoute> activeRoutes)
    {
        var result = new List<VehicleSnapshot>();
        if (activeRoutes.Count == 0) return result;

        var ambulanceNames = await db.Ambulances.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name);
        var riderNames = await db.Riders.AsNoTracking().Join(db.Users.AsNoTracking(), r => r.UserId, u => u.Id, (r, u) => new { r.Id, u.Name })
            .ToDictionaryAsync(x => x.Id, x => x.Name);

        foreach (var r in activeRoutes)
        {
            try
            {
                var state = routes.Position(r);
                var speed = r.Speed > 0 ? r.Speed : routes.SpeedMetersPerSecond;
                var name = r.VehicleType == "Ambulance"
                    ? ambulanceNames.GetValueOrDefault(r.VehicleId, "Ambulance " + r.VehicleId)
                    : riderNames.GetValueOrDefault(r.VehicleId, "Rider " + r.VehicleId);
                result.Add(new VehicleSnapshot(r.VehicleType, r.VehicleId, name, state.Lat, state.Lon, state.Finished,
                    state.RemainingMeters, state.RemainingMeters / speed, speed, state.RemainingPoints));
            }
            catch (Exception)
            {
                // a damaged route row must not break the whole map: skip that vehicle
            }
        }
        return result;
    }
}
