using MediRoute.Engine.Collections;
using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediRoute.Services;

public interface IOrderService
{
    Task<PlaceOrderResult> PlaceOrderAsync(PlaceOrderRequest request);                  // ORD-01
    Task<IReadOnlyList<OrderView>> GetOrdersAsync(int? customerId = null, bool activeOnly = false);   // ORD-02
    Task TransitionAsync(int orderId, OrderStatus next, string? reason = null);         // ORD-02 + stock release (A-12)
    Task CancelOwnOrderAsync(int customerId, int orderId);
}

/// <summary>
/// ORD-01, ORD-02, INV-04, A-11, A-12. Allocation is first-expiry-first-out: a min-heap of the usable batches proposes the next
/// batch and a conditional update decides, inside one transaction, so stock never goes negative even with concurrent orders.
/// Write order: validate in memory, commit the database transaction, then update the in-memory recall index.
/// </summary>
public sealed class OrderService(
    MediRouteDbContext db, EngineState engine, ISimulationClock clock, InventoryIndex index,
    IActiveRouteStore routes, ILogger<OrderService> log) : IOrderService
{
    private sealed class BatchOrder : IComparer<Batch>
    {
        public static readonly BatchOrder Instance = new();
        public int Compare(Batch? a, Batch? b)
        {
            var c = a!.Expiry.CompareTo(b!.Expiry);
            return c != 0 ? c : a.Id.CompareTo(b.Id);   // earliest expiry first, then lowest id
        }
    }

    public async Task<PlaceOrderResult> PlaceOrderAsync(PlaceOrderRequest request)
    {
        var lines = request.Items
            .Where(i => i.Quantity > 0)
            .GroupBy(i => i.MedicineId)
            .Select(g => new OrderLineInput(g.Key, g.Sum(x => x.Quantity)))
            .ToList();
        if (lines.Count == 0) return new PlaceOrderResult(false, null, "Choose at least one medicine.");
        if (lines.Count > Rules.MaxItemsPerOrder)
            return new PlaceOrderResult(false, null, $"An order can contain at most {Rules.MaxItemsPerOrder} different medicines.");
        if (lines.Any(l => l.Quantity > Rules.MaxQuantityPerItem))
            return new PlaceOrderResult(false, null, $"You can order at most {Rules.MaxQuantityPerItem} of one medicine.");
        if (!engine.Graph.ContainsNode(request.DeliveryNodeId))
            return new PlaceOrderResult(false, null, "Choose a delivery location on the map.");
        if (!await db.Users.AnyAsync(u => u.Id == request.CustomerId && u.IsActive))
            return new PlaceOrderResult(false, null, "Your account could not be found. Please log in again.");
        var openOrders = await db.Orders.CountAsync(o => o.CustomerId == request.CustomerId &&
            (o.Status == OrderStatus.Placed || o.Status == OrderStatus.Assigned || o.Status == OrderStatus.OutForDelivery));
        if (openOrders >= Rules.MaxActiveOrdersPerCustomer)
            return new PlaceOrderResult(false, null, $"You already have {openOrders} active orders. Please wait for them to be delivered.");

        await engine.WriteGate.WaitAsync();
        var created = new List<(Allocation Allocation, string BatchNo)>();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            var order = new Order
            {
                CustomerId = request.CustomerId,
                Priority = request.Urgent ? OrderPriority.Urgent : OrderPriority.Normal,
                Status = OrderStatus.Placed,
                DeliveryNodeId = request.DeliveryNodeId,
                CreatedAt = clock.Now
            };
            db.Orders.Add(order);
            await db.SaveChangesAsync();

            var today = clock.Now.Date;
            foreach (var line in lines)
            {
                var medicine = await db.Medicines.FindAsync(line.MedicineId);
                if (medicine is null)
                {
                    await tx.RollbackAsync();
                    db.ChangeTracker.Clear();
                    return new PlaceOrderResult(false, null, "A selected medicine no longer exists.");
                }

                var need = line.Quantity;
                var candidates = await db.Batches
                    .Where(b => b.MedicineId == line.MedicineId && b.Quantity > 0 && b.Expiry >= today)
                    .ToListAsync();

                var heap = new MinHeap<Batch>(BatchOrder.Instance);   // FEFO: the heap proposes the next batch
                foreach (var c in candidates) heap.Push(c);

                while (need > 0 && heap.TryPop(out var batch))   // expired batches were filtered out above and are never allocated
                {
                    var take = Math.Min(need, batch.Quantity);
                    var batchId = batch.Id;
                    var rows = await db.Batches
                        .Where(b => b.Id == batchId && b.Quantity >= take)
                        .ExecuteUpdateAsync(s => s.SetProperty(b => b.Quantity, b => b.Quantity - take));
                    if (rows == 0) continue;   // stock changed under us: the conditional update decided, try the next batch
                    var allocation = new Allocation { OrderId = order.Id, BatchId = batchId, Quantity = take };
                    db.Allocations.Add(allocation);
                    created.Add((allocation, batch.BatchNo));
                    need -= take;
                }

                if (need > 0)
                {
                    await tx.RollbackAsync();
                    db.ChangeTracker.Clear();
                    return new PlaceOrderResult(false, null, $"Not enough stock for {medicine.Name}.");
                }
                db.OrderItems.Add(new OrderItem { OrderId = order.Id, MedicineId = line.MedicineId, Quantity = line.Quantity });
            }

            db.RecordStatus("Order", order.Id, "", "Placed", clock.Now);
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            try { foreach (var (allocation, batchNo) in created) index.AddAllocation(batchNo, allocation.Id, order.Id, allocation.Quantity); }
            catch (Exception ex) { log.LogError(ex, "Recall index update failed; it will be rebuilt from the database."); index.MarkDirty(); }
            return new PlaceOrderResult(true, order.Id, null);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            // A database problem must never reach the customer as a crash: undo, clear and ask them to retry.
            log.LogError(ex, "Placing an order failed.");
            db.ChangeTracker.Clear();
            return new PlaceOrderResult(false, null, "The order could not be saved. Nothing was charged or reserved. Please try again.");
        }
        finally { engine.WriteGate.Release(); }
    }

    public async Task<IReadOnlyList<OrderView>> GetOrdersAsync(int? customerId = null, bool activeOnly = false)
    {
        var query = db.Orders.AsQueryable();
        if (customerId is int cid) query = query.Where(o => o.CustomerId == cid);
        if (activeOnly)
            query = query.Where(o => o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Failed && o.Status != OrderStatus.Cancelled);

        var orders = (await query.ToListAsync()).OrderByDescending(o => o.CreatedAt).ToList();
        var ids = orders.Select(o => o.Id).ToList();
        var items = await db.OrderItems.Where(i => ids.Contains(i.OrderId)).ToListAsync();
        var medicines = await db.Medicines.ToDictionaryAsync(m => m.Id, m => m.Name);
        var users = await db.Users.ToDictionaryAsync(u => u.Id, u => u.Name);
        var riderUsers = await db.Riders.ToDictionaryAsync(r => r.Id, r => r.UserId);

        return orders.Select(o =>
        {
            var (lat, lon) = engine.LatLon(o.DeliveryNodeId);
            var text = string.Join(", ", items.Where(i => i.OrderId == o.Id)
                .Select(i => $"{i.Quantity} x {medicines.GetValueOrDefault(i.MedicineId, "?")}"));
            string? rider = o.RiderId is int rid && riderUsers.TryGetValue(rid, out var uid)
                ? users.GetValueOrDefault(uid)
                : null;
            return new OrderView(o.Id, users.GetValueOrDefault(o.CustomerId, "?"), o.Status, o.Priority, o.CreatedAt,
                o.DeliveryNodeId, lat, lon, text, rider, o.FailureReason);
        }).ToList();
    }

    public async Task TransitionAsync(int orderId, OrderStatus next, string? reason = null)
    {
        await engine.WriteGate.WaitAsync();
        var releasedAllocationIds = new List<int>();
        int? riderToCheck = null;
        try
        {
            var order = await db.Orders.FindAsync(orderId) ?? throw new InvalidOperationException("Order not found.");
            if (!Transitions.CanOrder(order.Status, next))
                throw new InvalidOperationException($"An order cannot go from {order.Status} to {next}.");

            await using var tx = await db.Database.BeginTransactionAsync();

            if (next is OrderStatus.Failed or OrderStatus.Cancelled)   // A-12: return stock to its batches
            {
                var allocations = await db.Allocations.Where(a => a.OrderId == orderId && !a.Released).ToListAsync();
                foreach (var allocation in allocations)
                {
                    var qty = allocation.Quantity;
                    var batchId = allocation.BatchId;
                    await db.Batches.Where(b => b.Id == batchId)
                        .ExecuteUpdateAsync(s => s.SetProperty(b => b.Quantity, b => b.Quantity + qty));
                    allocation.Released = true;
                    releasedAllocationIds.Add(allocation.Id);
                }
            }

            var from = order.Status;
            order.Status = next;
            if (next == OrderStatus.Failed) order.FailureReason = Rules.Cut(string.IsNullOrWhiteSpace(reason) ? "Not specified" : reason.Trim(), 100);
            db.RecordStatus("Order", order.Id, from.ToString(), next.ToString(), clock.Now);

            // A rider whose last open order just ended (delivered, failed or cancelled) becomes available again.
            if (next is OrderStatus.Delivered or OrderStatus.Failed or OrderStatus.Cancelled && order.RiderId is int riderId)
            {
                var stillOpen = await db.Orders.AnyAsync(o => o.RiderId == riderId && o.Id != orderId &&
                    (o.Status == OrderStatus.Assigned || o.Status == OrderStatus.OutForDelivery));
                if (!stillOpen)
                {
                    var rider = await db.Riders.FindAsync(riderId);
                    if (rider is not null && rider.Status == RiderStatus.Busy)
                    {
                        rider.Status = RiderStatus.Available;
                        rider.CurrentNodeId = engine.WarehouseNodeId;
                    }
                    riderToCheck = riderId;
                }
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            if (releasedAllocationIds.Count > 0)
            {
                try { index.MarkReleased(releasedAllocationIds); }
                catch (Exception ex) { log.LogError(ex, "Recall index update failed; it will be rebuilt from the database."); index.MarkDirty(); }
            }
            if (riderToCheck is int finishedRider) await routes.RemoveAsync("Rider", finishedRider);
        }
        finally { engine.WriteGate.Release(); }
    }

    public async Task CancelOwnOrderAsync(int customerId, int orderId)
    {
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId)
                    ?? throw new InvalidOperationException("Order not found.");
        db.ChangeTracker.Clear();
        await TransitionAsync(order.Id, OrderStatus.Cancelled);
    }
}
