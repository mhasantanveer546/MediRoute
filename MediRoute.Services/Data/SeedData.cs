using MediRoute.Engine.Graphs;
using Microsoft.AspNetCore.Identity;
using MediRoute.Services;

namespace MediRoute.Services.Data;

/// <summary>
/// DATA-03: demo users, riders, ambulances, hospitals, medicines with batches and a seeded history of past orders and incidents.
/// Hospitals, ambulance stations and the warehouse are read from the loaded graph, so swapping
/// nodes.json / edges.json needs no code change (delete mediroute.db after swapping).
/// All randomness is seeded, so the same seed always produces the same data (one-click reset: DemoDataService).
/// </summary>
public static class SeedData
{
    /// <summary>
    /// Lists data that refers to map locations that do not exist in the loaded map. This happens when the map files
    /// are replaced but the old database is kept. Pages tolerate it, but the database should be reset.
    /// </summary>
    public static IReadOnlyList<string> FindProblems(MediRouteDbContext db, Graph graph)
    {
        var problems = new List<string>();
        var badHospitals = db.Hospitals.ToList().Count(h => !graph.ContainsNode(h.PoiId));
        var badAmbulances = db.Ambulances.ToList().Count(a => !graph.ContainsNode(a.CurrentNodeId) || !graph.ContainsNode(a.StationNodeId));
        var badRiders = db.Riders.ToList().Count(r => !graph.ContainsNode(r.CurrentNodeId));
        var badOrders = db.Orders.ToList().Count(o => !graph.ContainsNode(o.DeliveryNodeId));
        var badIncidents = db.Incidents.ToList().Count(i => !graph.ContainsNode(i.NodeId));
        if (badHospitals > 0) problems.Add($"{badHospitals} hospital(s)");
        if (badAmbulances > 0) problems.Add($"{badAmbulances} ambulance(s)");
        if (badRiders > 0) problems.Add($"{badRiders} rider(s)");
        if (badOrders > 0) problems.Add($"{badOrders} order(s)");
        if (badIncidents > 0) problems.Add($"{badIncidents} incident(s)");
        return problems;
    }

    public const int DefaultSeed = 2026;

    public static void Run(MediRouteDbContext db, Graph graph, int riderCapacity = 5, int seed = DefaultSeed)
    {
        if (db.Users.Any()) return;

        var hasher = new PasswordHasher<User>();
        User Make(string name, string phone, string role, string password)
        {
            var u = new User { Name = name, Phone = phone, Role = role, IsActive = true };
            u.PasswordHash = hasher.HashPassword(u, password);
            return u;
        }

        db.Users.AddRange(
            Make("Admin", "admin", Roles.Admin, "Admin@123"),
            Make("Dispatcher", "dispatcher", Roles.Dispatcher, "Dispatch@123"),
            Make("Rider One", "rider1", Roles.Rider, "Rider@123"),
            Make("Customer One", "customer", Roles.Customer, "Customer@123"));
        db.SaveChanges();

        SeedOperational(db, graph, riderCapacity, seed);
    }

    /// <summary>Everything except users: fleet, hospitals, catalog and stock, and the seeded history. Used at first start and by the reset.</summary>
    public static void SeedOperational(MediRouteDbContext db, Graph graph, int riderCapacity, int seed)
    {
        var warehouseNode = graph.Nodes.Where(n => n.Type == NodeType.Warehouse).OrderBy(n => n.Id).Select(n => (int?)n.Id).FirstOrDefault()
                            ?? graph.Nodes.OrderBy(n => n.Id).Select(n => (int?)n.Id).FirstOrDefault() ?? 0;

        foreach (var riderUser in db.Users.Where(u => u.Role == Roles.Rider).OrderBy(u => u.Id).ToList())
            db.Riders.Add(new Rider { UserId = riderUser.Id, Vehicle = "Bike", Capacity = Math.Clamp(riderCapacity, 1, Rules.MaxStopsPerBatch), CurrentNodeId = warehouseNode });

        var stations = graph.Nodes.Where(n => n.Type == NodeType.AmbulanceStation).OrderBy(n => n.Id).ToList();
        for (var i = 0; i < stations.Count; i++)
            db.Ambulances.Add(new Ambulance
            {
                Name = $"AMB-{i + 1}",
                CurrentNodeId = stations[i].Id,
                StationNodeId = stations[i].Id
            });

        foreach (var h in graph.Nodes.Where(n => n.Type == NodeType.Hospital).OrderBy(n => n.Id))
            db.Hospitals.Add(new Hospital
            {
                PoiId = h.Id,
                Name = Rules.Cut(h.Name ?? $"Hospital {h.Id}", 100),
                Specialties = "General",
                BedsTotal = 10,
                BedsFree = 10
            });

        var catalog = new (string Name, string Category, decimal Price)[]
        {
            ("Paracetamol 500mg", "Pain relief", 1.5m),
            ("Ibuprofen 400mg", "Pain relief", 2.0m),
            ("Amoxicillin 250mg", "Antibiotic", 4.0m),
            ("Azithromycin 500mg", "Antibiotic", 6.5m),
            ("Cetirizine 10mg", "Allergy", 1.2m),
            ("Omeprazole 20mg", "Stomach", 3.0m),
            ("ORS sachet", "Rehydration", 0.8m),
            ("Metformin 500mg", "Diabetes", 2.5m),
            ("Salbutamol inhaler", "Respiratory", 5.5m),
            ("Vitamin C 500mg", "Supplement", 1.0m),
        };
        var medicines = catalog.Select(c => new Medicine { Name = c.Name, Category = c.Category, Price = c.Price }).ToList();
        db.Medicines.AddRange(medicines);
        db.SaveChanges();

        var today = DateTime.UtcNow.Date;
        var batches = new List<Batch>();
        for (var i = 0; i < medicines.Count; i++)
        {
            batches.Add(new Batch { MedicineId = medicines[i].Id, BatchNo = $"B{i + 1:00}-A", Expiry = today.AddDays(20 + i * 7), Quantity = 40 });
            batches.Add(new Batch { MedicineId = medicines[i].Id, BatchNo = $"B{i + 1:00}-B", Expiry = today.AddDays(240 + i * 10), Quantity = 120 });
        }
        // One expired batch (never allocated) to demonstrate INV-04.
        batches.Add(new Batch { MedicineId = medicines[0].Id, BatchNo = "B01-OLD", Expiry = today.AddDays(-10), Quantity = 50 });
        db.Batches.AddRange(batches);
        db.SaveChanges();

        SeedHistory(db, graph, seed);
    }

    /// <summary>Past orders and incidents with status history, from a seeded random generator (same seed, same history).</summary>
    private static void SeedHistory(MediRouteDbContext db, Graph graph, int seed)
    {
        var customer = db.Users.Where(u => u.Role == Roles.Customer).OrderBy(u => u.Id).FirstOrDefault();
        var rider = db.Riders.OrderBy(r => r.Id).FirstOrDefault();
        if (customer is null || rider is null || graph.NodeCount == 0) return;

        var rng = new Random(seed);
        var now = DateTime.UtcNow;
        var nodes = graph.Nodes.Where(n => n.Type == NodeType.Junction).OrderBy(n => n.Id).Select(n => n.Id).ToList();
        if (nodes.Count == 0) nodes = graph.Nodes.OrderBy(n => n.Id).Select(n => n.Id).ToList();
        var medicines = db.Medicines.OrderBy(m => m.Id).ToList();
        var stock = db.Batches.ToList().Where(b => b.BatchNo.EndsWith("-B")).ToDictionary(b => b.MedicineId);

        for (var n = 0; n < 30; n++)
        {
            var created = now - TimeSpan.FromHours(rng.Next(12, 24 * 14));
            var roll = rng.NextDouble();
            var status = roll < 0.70 ? OrderStatus.Delivered : roll < 0.85 ? OrderStatus.Failed : OrderStatus.Cancelled;
            var order = new Order
            {
                CustomerId = customer.Id,
                Priority = rng.NextDouble() < 0.2 ? OrderPriority.Urgent : OrderPriority.Normal,
                Status = status,
                DeliveryNodeId = nodes[rng.Next(nodes.Count)],
                RiderId = status == OrderStatus.Cancelled ? null : rider.Id,
                StopSequence = status == OrderStatus.Cancelled ? null : 1,
                CreatedAt = created,
                FailureReason = status == OrderStatus.Failed ? Rules.FailureReasons[rng.Next(Rules.FailureReasons.Length)] : null
            };
            db.Orders.Add(order);
            db.SaveChanges();

            var lines = rng.Next(1, 4);
            var chosen = medicines.OrderBy(_ => rng.Next()).Take(lines).ToList();
            foreach (var m in chosen)
            {
                var qty = rng.Next(1, 5);
                if (!stock.TryGetValue(m.Id, out var batch) || batch.Quantity < qty) continue;
                db.OrderItems.Add(new OrderItem { OrderId = order.Id, MedicineId = m.Id, Quantity = qty });
                db.Allocations.Add(new Allocation { OrderId = order.Id, BatchId = batch.Id, Quantity = qty, Released = status != OrderStatus.Delivered });
                if (status == OrderStatus.Delivered) batch.Quantity -= qty;   // delivered stock is gone; failed and cancelled stock was returned
            }

            db.RecordStatus("Order", order.Id, "", "Placed", created);
            if (status == OrderStatus.Cancelled)
                db.RecordStatus("Order", order.Id, "Placed", "Cancelled", created.AddMinutes(rng.Next(2, 20)));
            else
            {
                var t = created.AddMinutes(5);
                db.RecordStatus("Order", order.Id, "Placed", "Assigned", t);
                t = t.AddMinutes(10);
                db.RecordStatus("Order", order.Id, "Assigned", "OutForDelivery", t);
                db.RecordStatus("Order", order.Id, "OutForDelivery", status.ToString(), t.AddMinutes(rng.Next(10, 40)));
            }
            db.SaveChanges();
        }

        var ambulances = db.Ambulances.OrderBy(a => a.Id).ToList();
        var hospitals = db.Hospitals.OrderBy(h => h.PoiId).ToList();
        if (ambulances.Count == 0) return;

        for (var n = 0; n < 12; n++)
        {
            var created = now - TimeSpan.FromHours(rng.Next(6, 24 * 14));
            var cancelled = rng.Next(6) == 0;
            var hospital = hospitals.Count > 0 ? hospitals[rng.Next(hospitals.Count)] : null;
            var incident = new Incident
            {
                Type = Rules.EmergencyTypes[rng.Next(Rules.EmergencyTypes.Length)],
                Severity = rng.Next(1, 4),
                NodeId = nodes[rng.Next(nodes.Count)],
                Status = IncidentStatus.Closed,
                AmbulanceId = ambulances[rng.Next(ambulances.Count)].Id,
                HospitalId = cancelled ? null : hospital?.PoiId,
                CreatedAt = created,
                CancelledAt = cancelled ? created.AddSeconds(8) : null
            };
            db.Incidents.Add(incident);
            db.SaveChanges();

            db.RecordStatus("Incident", incident.Id, "", "Reported", created);
            db.RecordStatus("Incident", incident.Id, "Reported", "Assigned", created.AddSeconds(2));
            if (cancelled)
                db.RecordStatus("Incident", incident.Id, "Assigned", "Closed", created.AddSeconds(8));
            else
            {
                db.RecordStatus("Incident", incident.Id, "Assigned", "EnRoute", created.AddSeconds(20));
                db.RecordStatus("Incident", incident.Id, "EnRoute", "OnScene", created.AddMinutes(6));
                db.RecordStatus("Incident", incident.Id, "OnScene", "Transporting", created.AddMinutes(16));
                db.RecordStatus("Incident", incident.Id, "Transporting", "AtHospital", created.AddMinutes(30));
                db.RecordStatus("Incident", incident.Id, "AtHospital", "Closed", created.AddMinutes(50));
            }
            db.SaveChanges();
        }
    }
}
