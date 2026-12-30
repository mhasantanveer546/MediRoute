using MediRoute.Engine.Collections;
using MediRoute.Engine.Graphs;
using MediRoute.Engine.Optimization;
using MediRoute.Engine.Routing;
using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediRoute.Services;

public interface IDeliveryService
{
    Task<DispatchResult> DispatchAsync();                                              // DEL-01
    Task<RiderPlan?> GetRiderPlanAsync(int userId);                                    // DEL-02, DEL-03
    Task StartTripAsync(int userId);                                                   // DEL-03
    Task MarkStopAsync(int userId, int orderId, bool delivered, string? reason);       // DEL-03
    Task SetStatusAsync(int userId, RiderStatus status);                               // DEL-03
}

/// <summary>
/// DEL-01..DEL-05 and ORD-03. Orders leave the queue in priority order (urgent first, then arrival) from a min-heap; the batch goes
/// to the nearest available rider (one multi-target Dijkstra from the warehouse); the stop order inside the batch comes only from
/// the tour: a Dijkstra distance matrix, nearest neighbour, improved by 2-opt, replaced by the exact Held-Karp tour for small batches.
/// </summary>
public sealed class DeliveryService(
    MediRouteDbContext db, EngineState engine, IRouter router, INearestFinder finder,
    IOrderService orders, ISimulationClock clock, IActiveRouteStore routes, SimulationSettings settings,
    ILogger<DeliveryService> log) : IDeliveryService
{
    private sealed class QueueOrder : IComparer<Order>
    {
        public static readonly QueueOrder Instance = new();
        public int Compare(Order? a, Order? b)
        {
            var c = b!.Priority.CompareTo(a!.Priority);                 // urgent (1) before normal (0)
            if (c != 0) return c;
            c = a.CreatedAt.CompareTo(b.CreatedAt);                     // then arrival time
            return c != 0 ? c : a.Id.CompareTo(b.Id);                   // then lower id
        }
    }

    private int StartNodeFor(Rider rider)
        => engine.Graph.ContainsNode(engine.WarehouseNodeId) ? engine.WarehouseNodeId : rider.CurrentNodeId;

    public async Task<DispatchResult> DispatchAsync()
    {
        await engine.WriteGate.WaitAsync();
        try
        {
            var queued = await db.Orders.Where(o => o.Status == OrderStatus.Placed).ToListAsync();
            if (queued.Count == 0) return new DispatchResult(0, null, "No orders are waiting.");

            var usable = queued.Where(o => engine.Graph.ContainsNode(o.DeliveryNodeId)).ToList();   // stale map data: leave those orders alone
            if (usable.Count == 0) return new DispatchResult(0, null, "The waiting orders have delivery points that are not on the loaded map.");

            var riders = await db.Riders.Where(r => r.Status == RiderStatus.Available).ToListAsync();
            if (riders.Count == 0) return new DispatchResult(0, null, "No rider is available. Orders stay in the queue.");

            var rider = riders.OrderBy(r => r.Id).First();
            var warehouseId = engine.WarehouseNodeId;
            if (engine.Graph.ContainsNode(warehouseId))   // DEL-01: nearest available rider from the warehouse
            {
                var byNode = riders.GroupBy(r => r.CurrentNodeId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Id).First());
                var found = finder.FindNearest(engine.Graph, warehouseId, byNode.ContainsKey);
                if (found.Found) rider = byNode[found.Path[^1]];
            }

            var heap = new MinHeap<Order>(QueueOrder.Instance);   // ORD-03: priority, then arrival time
            foreach (var o in usable) heap.Push(o);
            var capacity = Math.Clamp(rider.Capacity, 1, Rules.MaxStopsPerBatch);
            var batch = new List<Order>();
            while (batch.Count < capacity && heap.TryPop(out var next)) batch.Add(next);

            AssignTourSequence(batch, warehouseId);

            foreach (var order in batch)
            {
                order.RiderId = rider.Id;
                order.Status = OrderStatus.Assigned;
                db.RecordStatus("Order", order.Id, "Placed", "Assigned", clock.Now);
            }
            rider.Status = RiderStatus.Busy;
            await db.SaveChangesAsync();

            var riderUser = await db.Users.FindAsync(rider.UserId);
            return new DispatchResult(batch.Count, riderUser?.Name, null);
        }
        finally { engine.WriteGate.Release(); }
    }

    /// <summary>DEL-02/04/05: stop order = tour over the road-distance matrix. Falls back to arrival order if anything goes wrong.</summary>
    private void AssignTourSequence(List<Order> batch, int warehouseId)
    {
        try
        {
            if (batch.Count > 0 && engine.Graph.ContainsNode(warehouseId))
            {
                var nodes = new List<int> { warehouseId };
                nodes.AddRange(batch.Select(o => o.DeliveryNodeId));
                var matrix = DistanceMatrix.Build(engine.Graph, nodes);
                var tour = TourPlanner.Plan(matrix, settings.TourStrategy);
                if (TourMath.IsValidTour(tour, nodes.Count))
                {
                    for (var i = 1; i < tour.Count; i++) batch[tour[i] - 1].StopSequence = i;
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Tour planning failed; using arrival order.");
        }
        for (var i = 0; i < batch.Count; i++) batch[i].StopSequence = i + 1;
    }

    private static List<Order> InTourOrder(IEnumerable<Order> active)
        => active.OrderBy(o => o.StopSequence ?? int.MaxValue).ThenBy(o => o.Id).ToList();

    public async Task<RiderPlan?> GetRiderPlanAsync(int userId)
    {
        var rider = await db.Riders.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId);
        if (rider is null) return null;

        var active = await db.Orders.AsNoTracking()
            .Where(o => o.RiderId == rider.Id && (o.Status == OrderStatus.Assigned || o.Status == OrderStatus.OutForDelivery))
            .ToListAsync();
        var ordered = InTourOrder(active);

        var stops = new List<RiderStop>();
        var route = new List<double[]>();
        double distance = 0, eta = 0;

        var start = StartNodeFor(rider);
        var current = start;
        var sequence = 1;
        foreach (var order in ordered)
        {
            if (!engine.Graph.TryGetNode(order.DeliveryNodeId, out var node)) continue;   // stale data: skip, never crash
            stops.Add(new RiderStop(sequence++, order.Id, node.Id, node.Lat, node.Lon, order.Status.ToString(), order.Priority.ToString()));
            var leg = router.FindPath(engine.Graph, current, node.Id);
            if (leg.Found)
            {
                route.AddRange(RouteGeometry.ToLonLat(engine.Graph, leg.Path));
                distance += leg.Distance;
                eta += leg.EtaSeconds;
            }
            current = node.Id;
        }
        if (stops.Count > 0)   // closed tour: back to the warehouse
        {
            var back = router.FindPath(engine.Graph, current, start);
            if (back.Found)
            {
                route.AddRange(RouteGeometry.ToLonLat(engine.Graph, back.Path));
                distance += back.Distance;
                eta += back.EtaSeconds;
            }
        }

        var canStart = ordered.Any(o => o.Status == OrderStatus.Assigned);
        return new RiderPlan(rider.Id, rider.Status, stops, route, distance, eta, canStart);
    }

    public async Task StartTripAsync(int userId)
    {
        var rider = await db.Riders.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId)
                    ?? throw new InvalidOperationException("You are not a rider.");
        var assigned = await db.Orders.AsNoTracking()
            .Where(o => o.RiderId == rider.Id && o.Status == OrderStatus.Assigned)
            .ToListAsync();
        if (assigned.Count == 0) throw new InvalidOperationException("You have no assigned orders to start.");

        foreach (var order in InTourOrder(assigned))
            await orders.TransitionAsync(order.Id, OrderStatus.OutForDelivery);

        // MAP-06: from now on the server moves the rider along the tour (position from the simulation clock, A-9).
        await engine.WriteGate.WaitAsync();
        try
        {
            var all = await db.Orders.AsNoTracking()
                .Where(o => o.RiderId == rider.Id && o.Status == OrderStatus.OutForDelivery).ToListAsync();
            var start = StartNodeFor(rider);
            var stopNodes = InTourOrder(all).Select(o => o.DeliveryNodeId).Where(engine.Graph.ContainsNode).ToList();
            stopNodes.Add(start);   // closed tour back to the warehouse
            var planned = RoutePlanning.PathThrough(router, engine.Graph, start, stopNodes);
            if (planned.Ok) await routes.UpsertAsync("Rider", rider.Id, planned.Path, planned.Waypoints);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Could not create the rider's animated route; the trip itself is unaffected.");
        }
        finally { engine.WriteGate.Release(); }
    }

    public async Task MarkStopAsync(int userId, int orderId, bool delivered, string? reason)
    {
        var rider = await db.Riders.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId)
                    ?? throw new InvalidOperationException("You are not a rider.");
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId && o.RiderId == rider.Id)
                    ?? throw new InvalidOperationException("That order is not assigned to you.");
        if (order.Status != OrderStatus.OutForDelivery) throw new InvalidOperationException("Start the trip before marking a stop.");
        if (!delivered && !Rules.FailureReasons.Contains(reason?.Trim() ?? ""))
            throw new InvalidOperationException("Choose a reason for the failed delivery.");

        db.ChangeTracker.Clear();
        await orders.TransitionAsync(orderId, delivered ? OrderStatus.Delivered : OrderStatus.Failed, reason);

        // OrderService frees the rider when the last open order ends; a free rider picks up waiting orders (DEL-01 "rider-available event").
        var stillBusy = await db.Orders.AsNoTracking().AnyAsync(o =>
            o.RiderId == rider.Id && (o.Status == OrderStatus.Assigned || o.Status == OrderStatus.OutForDelivery));
        if (!stillBusy) await TryAutoDispatchAsync();
    }

    public async Task SetStatusAsync(int userId, RiderStatus status)
    {
        var rider = await db.Riders.FirstOrDefaultAsync(r => r.UserId == userId)
                    ?? throw new InvalidOperationException("You are not a rider.");
        if (rider.Status == RiderStatus.Busy) throw new InvalidOperationException("Finish your deliveries first.");
        if (status == RiderStatus.Busy) throw new InvalidOperationException("Busy is set automatically when you get orders.");
        rider.Status = status;
        await db.SaveChangesAsync();
        if (status == RiderStatus.Available) await TryAutoDispatchAsync();
    }

    private async Task TryAutoDispatchAsync()
    {
        try { await DispatchAsync(); }
        catch (Exception ex) { log.LogWarning(ex, "Automatic dispatch failed; the dispatcher can dispatch manually."); }
    }
}
