using MediRoute.Engine.Graphs;
using MediRoute.Services;
using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;

namespace MediRoute.Tests;

/// <summary>
/// Integration tests for the services on a real SQLite database and the demo map (PRD Appendix C: AUTH..DATA rows marked "Integration").
/// Each test gets its own database.
/// </summary>
public class ServiceTests
{
    private static PlaceOrderRequest Order(ServiceHarness h, int medicineId, int qty, bool urgent = false, int nodeSkip = 0, int? customerId = null)
        => new(customerId ?? h.CustomerId(), h.Junction(nodeSkip), urgent, new[] { new OrderLineInput(medicineId, qty) });

    // ------------------------------------------------------------------ seed and reset (DATA-03)

    [Fact]
    public async Task Seed_CreatesFleetHospitalsStockAndSeededHistory()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        Assert.True(await s.Db.Users.AnyAsync());
        Assert.True(await s.Db.Ambulances.AnyAsync());
        Assert.True(await s.Db.Hospitals.AnyAsync());
        Assert.Equal(30, await s.Db.Orders.CountAsync());
        Assert.Equal(12, await s.Db.Incidents.CountAsync());
        Assert.True(await s.Db.StatusHistory.AnyAsync());
    }

    [Fact]
    public async Task Reset_ReturnsToTheSameKnownState_AndClearsRoadsAndRoutes()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var p = await s.Orders.PlaceOrderAsync(Order(h, 1, 2));
        Assert.True(p.Success);
        var edge = h.Engine.Graph.Edges.First().Id;
        await s.Roads.SetStatusAsync("test", edge, EdgeStatus.Blocked);

        await s.Demo.ResetAsync("test");

        using var after = h.NewScope();
        Assert.Equal(30, await after.Db.Orders.CountAsync());   // the new order is gone, the seeded history is back
        Assert.Equal(12, await after.Db.Incidents.CountAsync());
        Assert.Equal(EdgeStatus.Open, h.Engine.Graph.GetEdgeStatus(edge));
        Assert.False(await after.Db.EdgeStates.AnyAsync());
        Assert.True(await after.Db.Users.AnyAsync());           // accounts are kept
    }

    // ------------------------------------------------------------------ inventory (INV-02..05)

    [Fact]
    public async Task Catalog_PrefixSearchAndSorting()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var found = await s.Inventory.GetCatalogAsync("para", null);
        Assert.Single(found);
        Assert.Equal("Paracetamol 500mg", found[0].Name);

        var byPrice = await s.Inventory.GetCatalogAsync(null, "price");
        for (var i = 1; i < byPrice.Count; i++) Assert.True(byPrice[i - 1].Price <= byPrice[i].Price);

        var suggestions = await s.Inventory.SuggestAsync("a");
        Assert.True(suggestions.Count >= 2);
        Assert.Empty(await s.Inventory.GetCatalogAsync("zzzz", null));
    }

    [Fact]
    public async Task Fefo_UsesTheEarliestExpiryFirst_SpillsToTheNextBatch_AndNeverUsesExpiredStock()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var medicine = await s.Db.Medicines.FirstAsync(m => m.Name == "Paracetamol 500mg");
        var batches = await s.Db.Batches.Where(b => b.MedicineId == medicine.Id).ToListAsync();
        var earliest = batches.Where(b => b.Expiry >= DateTime.UtcNow.Date).OrderBy(b => b.Expiry).First();
        var next = batches.Where(b => b.Expiry >= DateTime.UtcNow.Date).OrderBy(b => b.Expiry).Skip(1).First();
        var expired = batches.First(b => b.Expiry < DateTime.UtcNow.Date);

        earliest.Quantity = 12;   // the first batch holds less than the order wants (the limit is 20 of one medicine per order)
        await s.Db.SaveChangesAsync();

        var result = await s.Orders.PlaceOrderAsync(Order(h, medicine.Id, 15));
        Assert.True(result.Success);

        s.Db.ChangeTracker.Clear();
        var allocations = await s.Db.Allocations.Where(a => a.OrderId == result.OrderId).ToListAsync();
        Assert.Equal(2, allocations.Count);
        Assert.Equal(12, allocations.First(a => a.BatchId == earliest.Id).Quantity);
        Assert.Equal(3, allocations.First(a => a.BatchId == next.Id).Quantity);
        Assert.DoesNotContain(allocations, a => a.BatchId == expired.Id);
        Assert.Equal(0, (await s.Db.Batches.FindAsync(earliest.Id))!.Quantity);
    }

    [Fact]
    public async Task CancelOrFail_ReturnsStock_AndRecallFlagsTheReleasedAllocation()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var medicine = await s.Db.Medicines.FirstAsync(m => m.Name == "Ibuprofen 400mg");
        var before = (await s.Db.Batches.Where(b => b.MedicineId == medicine.Id).ToListAsync()).Sum(b => b.Quantity);

        var placed = await s.Orders.PlaceOrderAsync(Order(h, medicine.Id, 3));
        Assert.True(placed.Success);
        var batchNo = (await s.Db.Batches.FindAsync((await s.Db.Allocations.FirstAsync(a => a.OrderId == placed.OrderId)).BatchId))!.BatchNo;

        var rows = await s.Inventory.RecallAsync(batchNo);
        Assert.Contains(rows, r => r.OrderId == placed.OrderId && !r.Released);

        await s.Orders.CancelOwnOrderAsync(h.CustomerId(), placed.OrderId!.Value);

        s.Db.ChangeTracker.Clear();
        Assert.Equal(before, (await s.Db.Batches.Where(b => b.MedicineId == medicine.Id).ToListAsync()).Sum(b => b.Quantity));
        Assert.Contains(await s.Inventory.RecallAsync(batchNo), r => r.OrderId == placed.OrderId && r.Released);
        Assert.Empty(await s.Inventory.RecallAsync("NO-SUCH-BATCH"));
    }

    [Fact]
    public async Task ConcurrentOrders_NeverMakeStockNegative()
    {
        using var h = new ServiceHarness();
        int medicineId;
        using (var s = h.NewScope())
        {
            var medicine = await s.Db.Medicines.FirstAsync(m => m.Name == "Cetirizine 10mg");
            var batches = await s.Db.Batches.Where(b => b.MedicineId == medicine.Id).ToListAsync();
            for (var i = 0; i < batches.Count; i++) batches[i].Quantity = i == 0 ? 10 : 0;   // exactly 10 units in total
            await s.Db.SaveChangesAsync();
            medicineId = medicine.Id;
        }

        var customers = h.CreateCustomers(25);
        var results = await Task.WhenAll(Enumerable.Range(0, 25).Select(async i =>
        {
            using var scope = h.NewScope();
            return await scope.Orders.PlaceOrderAsync(Order(h, medicineId, 1, nodeSkip: i % 5, customerId: customers[i]));
        }));

        Assert.Equal(10, results.Count(r => r.Success));
        using var check = h.NewScope();
        Assert.All(await check.Db.Batches.ToListAsync(), b => Assert.True(b.Quantity >= 0));
        Assert.Equal(0, (await check.Db.Batches.Where(b => b.MedicineId == medicineId).ToListAsync()).Sum(b => b.Quantity));
    }

    [Fact]
    public async Task OrderLimits_AreEnforcedOnTheServer()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        Assert.False((await s.Orders.PlaceOrderAsync(Order(h, 1, 21))).Success);   // more than 20 of one medicine
        Assert.False((await s.Orders.PlaceOrderAsync(Order(h, 1, 0))).Success);
        Assert.False((await s.Orders.PlaceOrderAsync(Order(h, 9999, 1))).Success);   // unknown medicine
        Assert.False((await s.Orders.PlaceOrderAsync(new PlaceOrderRequest(h.CustomerId(), 987654, false, new[] { new OrderLineInput(1, 1) }))).Success);   // not a map node
        Assert.False((await s.Orders.PlaceOrderAsync(new PlaceOrderRequest(h.CustomerId(), h.Junction(), false, Array.Empty<OrderLineInput>()))).Success);
    }

    // ------------------------------------------------------------------ delivery (DEL-01..DEL-05, ORD-02, ORD-03)

    [Fact]
    public async Task Dispatch_UrgentOrdersGoFirst_WithinCapacity_WithAValidTour_AndRiderIsFreedAfterTheTrip()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var ids = new List<int>();
        var customers = h.CreateCustomers(7);
        for (var i = 0; i < 7; i++)   // capacity is 5, so two must wait; the two urgent ones are placed last
        {
            var r = await s.Orders.PlaceOrderAsync(Order(h, 1 + i % 3, 1, urgent: i >= 5, nodeSkip: i * 3, customerId: customers[i]));
            Assert.True(r.Success);
            ids.Add(r.OrderId!.Value);
        }

        var dispatched = await s.Delivery.DispatchAsync();
        Assert.Equal(5, dispatched.OrdersAssigned);

        s.Db.ChangeTracker.Clear();
        var assigned = await s.Db.Orders.Where(o => o.Status == OrderStatus.Assigned).ToListAsync();
        Assert.Equal(5, assigned.Count);
        Assert.Contains(assigned, o => o.Id == ids[5]);   // urgent orders were batched first
        Assert.Contains(assigned, o => o.Id == ids[6]);
        Assert.Equal(Enumerable.Range(1, 5), assigned.Select(o => o.StopSequence!.Value).OrderBy(x => x));

        // no rider is free now: the rest of the queue waits
        Assert.Equal(0, (await s.Delivery.DispatchAsync()).OrdersAssigned);

        var riderUser = h.RiderUserId();
        await s.Delivery.StartTripAsync(riderUser);
        var feed = await s.Vehicles.GetForRiderUserAsync(riderUser);
        Assert.Single(feed.Vehicles);   // MAP-06: the rider is on the map

        var plan = await s.Delivery.GetRiderPlanAsync(riderUser);
        foreach (var stop in plan!.Stops) await s.Delivery.MarkStopAsync(riderUser, stop.OrderId, delivered: true, reason: null);

        s.Db.ChangeTracker.Clear();
        Assert.Equal(0, (await s.Vehicles.GetForRiderUserAsync(riderUser)).Vehicles.Count);   // route removed when the trip ends
        // the rider became available again and picked up the two orders that were waiting
        Assert.Equal(2, await s.Db.Orders.CountAsync(o => o.Status == OrderStatus.Assigned));
    }

    [Fact]
    public async Task Order_FollowsOnlyLegalTransitions()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var placed = await s.Orders.PlaceOrderAsync(Order(h, 1, 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.Orders.TransitionAsync(placed.OrderId!.Value, OrderStatus.Delivered));
        await s.Orders.CancelOwnOrderAsync(h.CustomerId(), placed.OrderId.Value);
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.Orders.TransitionAsync(placed.OrderId.Value, OrderStatus.Assigned));
    }

    // ------------------------------------------------------------------ emergency (EMG-01..05, DISP-01..04)

    [Fact]
    public async Task Emergency_AssignsTheNearestAmbulance_WaitsWhenNoneIsFree_AndCancelFreesTheUnit()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var node = h.Junction(5);

        // the assigned ambulance must equal an exhaustive search over the free ambulances
        var free = await s.Db.Ambulances.ToListAsync();
        var expected = free.Select(a => (Amb: a, Route: h.Finder.FindPath(h.Engine.Graph, node, a.CurrentNodeId)))
            .Where(x => x.Route.Found).OrderBy(x => x.Route.Distance).ThenBy(x => x.Amb.Id).First();

        var first = await s.Emergency.ReportAsync(new EmergencyReport(node, "Cardiac", 3));
        Assert.Equal(expected.Amb.Id, first.AmbulanceId);
        Assert.NotNull(first.Route);

        // use up every other ambulance, then the next report must wait
        var count = free.Count;
        for (var i = 1; i < count; i++) await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(5 + i), "Accident", 2));
        var waiting = await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(20), "Other", 1));
        Assert.Null(waiting.AmbulanceId);
        Assert.Equal("Waiting for unit", waiting.Status);

        // EMG-05: cancelling the first incident frees its unit, and the waiting incident gets it automatically
        await s.Emergency.CancelAsync(first.IncidentId);
        s.Db.ChangeTracker.Clear();
        var again = await s.Db.Incidents.FindAsync(waiting.IncidentId);
        Assert.Equal(IncidentStatus.Assigned, again!.Status);
        Assert.Equal(expected.Amb.Id, again.AmbulanceId);
    }

    [Fact]
    public async Task Incident_WalksTheLifecycle_BedsDecrementAndAreRestored_AndIllegalStepsAreRejected()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var incident = await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(7), "Accident", 2));
        var id = incident.IncidentId;
        var bedsBefore = await s.Db.Hospitals.SumAsync(x => x.BedsFree);

        await Assert.ThrowsAsync<InvalidOperationException>(() => s.Dispatch.AdvanceAsync(id, IncidentStatus.Transporting));   // skipping steps
        await s.Dispatch.AdvanceAsync(id, IncidentStatus.EnRoute);
        await s.Dispatch.AdvanceAsync(id, IncidentStatus.OnScene);
        var transporting = await s.Dispatch.AdvanceAsync(id, IncidentStatus.Transporting);
        Assert.Null(transporting.Warning);
        s.Db.ChangeTracker.Clear();
        Assert.Equal(bedsBefore - 1, await s.Db.Hospitals.SumAsync(x => x.BedsFree));
        Assert.NotNull((await s.Db.Incidents.FindAsync(id))!.HospitalId);

        await s.Dispatch.AdvanceAsync(id, IncidentStatus.AtHospital);
        await s.Dispatch.AdvanceAsync(id, IncidentStatus.Closed);
        s.Db.ChangeTracker.Clear();
        Assert.Equal(bedsBefore, await s.Db.Hospitals.SumAsync(x => x.BedsFree));
        Assert.All(await s.Db.Ambulances.ToListAsync(), a => Assert.Equal(AmbulanceStatus.Available, a.Status));
    }

    [Fact]
    public async Task WhenEveryHospitalIsFull_TheNearestIsUsedAndTheDispatcherIsWarned()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        foreach (var hospital in await s.Db.Hospitals.ToListAsync()) hospital.BedsFree = 0;
        await s.Db.SaveChangesAsync();

        var id = (await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(3), "Cardiac", 3))).IncidentId;
        await s.Dispatch.AdvanceAsync(id, IncidentStatus.EnRoute);
        await s.Dispatch.AdvanceAsync(id, IncidentStatus.OnScene);
        var result = await s.Dispatch.AdvanceAsync(id, IncidentStatus.Transporting);

        Assert.NotNull(result.Warning);
        s.Db.ChangeTracker.Clear();
        Assert.NotNull((await s.Db.Incidents.FindAsync(id))!.HospitalId);
        Assert.All(await s.Db.Hospitals.ToListAsync(), x => Assert.True(x.BedsFree >= 0));   // beds never negative

        // closing must not create a bed that was never taken
        await s.Dispatch.AdvanceAsync(id, IncidentStatus.AtHospital);
        await s.Dispatch.AdvanceAsync(id, IncidentStatus.Closed);
        s.Db.ChangeTracker.Clear();
        Assert.All(await s.Db.Hospitals.ToListAsync(), x => Assert.Equal(0, x.BedsFree));
    }

    [Fact]
    public async Task AnUnreachableWaitingIncident_DoesNotBlockTheOnesBehindIt()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var units = await s.Db.Ambulances.CountAsync();
        var busy = new List<int>();
        for (var i = 0; i < units; i++)
            busy.Add((await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(5 + i), "Accident", 2))).IncidentId);

        // a dead-end junction whose only road is then blocked
        var graph = h.Engine.Graph;
        var deadEnd = graph.Nodes.Where(n => n.Type == NodeType.Junction && graph.EdgesOf(n.Id).Count == 1).OrderBy(n => n.Id).Last().Id;
        var blocked = await s.Emergency.ReportAsync(new EmergencyReport(deadEnd, "Cardiac", 3));
        var behind = await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(20), "Other", 1));
        graph.SetEdgeStatus(graph.EdgesOf(deadEnd)[0].Id, EdgeStatus.Blocked);

        await s.Emergency.CancelAsync(busy[0]);   // frees one unit
        s.Db.ChangeTracker.Clear();

        Assert.Equal(IncidentStatus.Reported, (await s.Db.Incidents.FindAsync(blocked.IncidentId))!.Status);
        Assert.Equal(IncidentStatus.Assigned, (await s.Db.Incidents.FindAsync(behind.IncidentId))!.Status);
    }

    [Fact]
    public async Task Emergency_BadInputIsRejected_NotCrashed()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        await Assert.ThrowsAsync<ArgumentException>(() => s.Emergency.ReportAsync(new EmergencyReport(987654, "Cardiac", 2)));
        await Assert.ThrowsAsync<ArgumentException>(() => s.Emergency.ReportAsync(new EmergencyReport(h.Junction(), "Alien", 2)));
        await Assert.ThrowsAsync<ArgumentException>(() => s.Emergency.ReportAsync(new EmergencyReport(h.Junction(), "Cardiac", 9)));
        await Assert.ThrowsAsync<ArgumentException>(() => s.Emergency.ReportAsync(null!));
    }

    // ------------------------------------------------------------------ road blocking and re-routing (MAP-05, ROUTE-04)

    [Fact]
    public async Task BlockingARoadOnAnActiveRoute_ReroutesFromTheVehicleAndAvoidsIt_AndSurvivesARestart()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var report = await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(10), "Accident", 2));
        Assert.NotNull(report.AmbulanceId);

        var route = (await s.Routes.AllAsync()).Single(r => r.VehicleId == report.AmbulanceId);
        var oldPath = s.Routes.PathOf(route);
        Assert.True(oldPath.Count >= 2);
        var blocked = h.Engine.Graph.FindEdge(oldPath[0], oldPath[1]);   // the first road the vehicle will use
        Assert.NotNull(blocked);

        var change = await s.Roads.SetStatusAsync("test", blocked!.Id, EdgeStatus.Blocked);
        Assert.Equal("Blocked", change.Status);

        s.Db.ChangeTracker.Clear();
        var updated = (await s.Routes.AllAsync()).Single(r => r.VehicleId == report.AmbulanceId);
        var newPath = s.Routes.PathOf(updated);
        if (change.RoutesRerouted > 0)
        {
            for (var i = 1; i < newPath.Count; i++)
            {
                var a = newPath[i - 1]; var b = newPath[i];
                Assert.False((a == blocked.From && b == blocked.To) || (a == blocked.To && b == blocked.From));   // the closed road is not used
            }
            Assert.Equal(oldPath[^1], newPath[^1]);   // still goes to the same place
        }

        // restart: memory is rebuilt from the database (MAP-05 "state restored after restart")
        h.Engine.Graph.ReplaceEdgeStates(Array.Empty<KeyValuePair<int, EdgeStatus>>());
        Assert.Equal(EdgeStatus.Open, h.Engine.Graph.GetEdgeStatus(blocked.Id));
        await s.Roads.LoadFromDatabaseAsync();
        Assert.Equal(EdgeStatus.Blocked, h.Engine.Graph.GetEdgeStatus(blocked.Id));

        await s.Roads.SetStatusAsync("test", blocked.Id, EdgeStatus.Open);
        Assert.Equal(EdgeStatus.Open, h.Engine.Graph.GetEdgeStatus(blocked.Id));
        await Assert.ThrowsAsync<ArgumentException>(() => s.Roads.SetStatusAsync("test", 99999999, EdgeStatus.Blocked));
    }

    [Fact]
    public async Task Vehicle_PositionComesFromTheServerClock_AndSimulationSpeedIsValidated()
    {
        using var h = new ServiceHarness();
        using var s = h.NewScope();
        var report = await s.Emergency.ReportAsync(new EmergencyReport(h.Junction(12), "Cardiac", 3));
        Assert.NotNull(report.AmbulanceId);

        var feed = await s.Vehicles.GetAllAsync();
        var vehicle = feed.Vehicles.Single(v => v.Type == "Ambulance" && v.Id == report.AmbulanceId);
        Assert.True(vehicle.Route.Count >= 1);
        Assert.True(vehicle.RemainingMeters >= 0);

        Assert.Throws<ArgumentException>(() => s.Vehicles.SetSimulationSpeed(3));
        s.Vehicles.SetSimulationSpeed(10);
        Assert.Equal(10, s.Vehicles.SimulationSpeed);
        s.Vehicles.SetSimulationSpeed(1);
    }
}