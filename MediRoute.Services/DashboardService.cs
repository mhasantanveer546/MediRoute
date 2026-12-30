using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;

namespace MediRoute.Services;

public interface IDashboardService
{
    Task<DashboardCounts> GetAsync();   // DASH-01 (minimum viable: counts)
}

public sealed class DashboardService(MediRouteDbContext db, ISimulationClock clock) : IDashboardService
{
    public async Task<DashboardCounts> GetAsync()
    {
        var today = clock.Now.Date;
        var soon = today.AddDays(30);

        var activeOrders = await db.Orders.CountAsync(o =>
            o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Failed && o.Status != OrderStatus.Cancelled);
        var waitingOrders = await db.Orders.CountAsync(o => o.Status == OrderStatus.Placed);
        var activeIncidents = await db.Incidents.CountAsync(i => i.Status != IncidentStatus.Closed);
        var waitingIncidents = await db.Incidents.CountAsync(i => i.Status == IncidentStatus.Reported);
        var availableRiders = await db.Riders.CountAsync(r => r.Status == RiderStatus.Available);
        var availableAmbulances = await db.Ambulances.CountAsync(a => a.Status == AmbulanceStatus.Available);
        var nearExpiry = await db.Batches.CountAsync(b => b.Quantity > 0 && b.Expiry >= today && b.Expiry <= soon);

        var activityStart = today.AddDays(-6);
        var history = await db.StatusHistory.AsNoTracking()
            .Where(h => h.At >= activityStart)
            .ToListAsync();
        var weeklyActivity = Enumerable.Range(0, 7).Select(offset =>
        {
            var date = activityStart.AddDays(offset);
            return new ActivityDay(date,
                history.Count(h => h.At.Date == date && h.EntityType == "Order"),
                history.Count(h => h.At.Date == date && h.EntityType == "Incident"));
        }).ToList();

        var hospitals = (await db.Hospitals.ToListAsync())
            .OrderBy(h => h.Name)
            .Select(h => new HospitalLoad(h.Name, h.BedsFree, h.BedsTotal))
            .ToList();

        var users = await db.Users.ToDictionaryAsync(u => u.Id, u => u.Name);
        var fleet = new List<FleetRow>();
        foreach (var r in await db.Riders.ToListAsync())
            fleet.Add(new FleetRow(users.GetValueOrDefault(r.UserId, $"Rider {r.Id}"), "Rider", r.Status.ToString()));
        foreach (var a in await db.Ambulances.ToListAsync())
            fleet.Add(new FleetRow(a.Name, "Ambulance", a.Status.ToString()));

        return new DashboardCounts(activeOrders, waitingOrders, activeIncidents, waitingIncidents,
            availableRiders, availableAmbulances, nearExpiry, hospitals, fleet, weeklyActivity);
    }
}
