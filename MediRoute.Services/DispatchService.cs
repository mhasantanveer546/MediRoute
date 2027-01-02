using MediRoute.Engine.Collections;
using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;
using MediRoute.Services.Data;
using MediRoute.Engine.Spatial;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediRoute.Services;

public interface IDispatchService
{
    Task<IReadOnlyList<IncidentView>> GetIncidentsAsync();                 // DISP-01
    Task<AssignResult?> TryAssignAmbulanceAsync(int incidentId);           // DISP-02
    Task<AdvanceResult> AdvanceAsync(int incidentId, IncidentStatus next); // DISP-03, DISP-04 (returns a warning to show the dispatcher, if any)
}

/// <summary>
/// DISP-01..DISP-04 and EMG-04. The incident queue is a min-heap (severity, then waiting time); the nearest free ambulance comes from
/// one multi-target Dijkstra from the incident; the hospital is the nearest by road with free beds, found with the KD-tree and a
/// lazy predicate (SPATIAL-03), falling back to the nearest overall with a warning when every hospital is full (A-13).
/// Ambulances move along an ActiveRoute whose position the server computes from the simulation clock (A-9).
/// </summary>
public sealed class DispatchService(
    MediRouteDbContext db, EngineState engine, IRouter router, INearestFinder finder, ISimulationClock clock,
    SpatialContext spatial, IActiveRouteStore routes, ILogger<DispatchService> log)
    : IDispatchService
{
    private sealed class QueueOrder : IComparer<Incident>
    {
        public static readonly QueueOrder Instance = new();
        public int Compare(Incident? a, Incident? b)
        {
            var c = b!.Severity.CompareTo(a!.Severity);          // most severe first
            if (c != 0) return c;
            c = a.CreatedAt.CompareTo(b.CreatedAt);              // then the one that has waited longest
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        }
    }

    public async Task<IReadOnlyList<IncidentView>> GetIncidentsAsync()
    {
        var open = await db.Incidents.AsNoTracking().Where(i => i.Status != IncidentStatus.Closed).ToListAsync();
        var heap = new MinHeap<Incident>(QueueOrder.Instance);   // DISP-01
        foreach (var i in open) heap.Push(i);

        var ambulances = await db.Ambulances.AsNoTracking().ToDictionaryAsync(a => a.Id);
        var hospitals = await db.Hospitals.AsNoTracking().ToDictionaryAsync(h => h.PoiId);
        var active = (await routes.AllAsync()).Where(r => r.VehicleType == "Ambulance").ToDictionary(r => r.VehicleId);

        var views = new List<IncidentView>();
        while (heap.TryPop(out var inc))
        {
            var (lat, lon) = engine.LatLon(inc.NodeId);
            ambulances.TryGetValue(inc.AmbulanceId ?? -1, out var amb);
            hospitals.TryGetValue(inc.HospitalId ?? -1, out var hosp);

            IReadOnlyList<double[]>? route = null;
            double? eta = null;
            if (amb is not null && active.TryGetValue(amb.Id, out var live) && inc.Status is IncidentStatus.Assigned or IncidentStatus.EnRoute or IncidentStatus.Transporting)
            {
                var state = routes.Position(live);   // the vehicle's real remaining route, from the simulation clock
                route = state.RemainingPoints;
                eta = state.RemainingMeters / (live.Speed > 0 ? live.Speed : routes.SpeedMetersPerSecond);
            }
            else
            {
                RouteResult? leg = null;
                if (amb is not null && inc.Status is IncidentStatus.Assigned or IncidentStatus.EnRoute)
                    leg = router.FindPath(engine.Graph, amb.CurrentNodeId, inc.NodeId);
                else if (hosp is not null && inc.Status == IncidentStatus.Transporting)
                    leg = router.FindPath(engine.Graph, inc.NodeId, hosp.PoiId);
                if (leg is { Found: true })
                {
                    route = RouteGeometry.ToLonLat(engine.Graph, leg.Path);
                    eta = leg.EtaSeconds;
                }
            }
            views.Add(new IncidentView(inc.Id, inc.Type, inc.Severity, inc.Status, amb?.Name, hosp?.Name,
                lat, lon, inc.CreatedAt, route, eta));
        }
        return views;
    }

    public async Task<AssignResult?> TryAssignAmbulanceAsync(int incidentId)
    {
        await engine.WriteGate.WaitAsync();
        try
        {
            var inc = await db.Incidents.FindAsync(incidentId);
            return inc is null ? null : await TryAssignCoreAsync(inc);
        }
        finally { engine.WriteGate.Release(); }
    }

    public async Task<AdvanceResult> AdvanceAsync(int incidentId, IncidentStatus next)
    {
        await engine.WriteGate.WaitAsync();
        try
        {
            var inc = await db.Incidents.FindAsync(incidentId)
                      ?? throw new InvalidOperationException("Incident not found.");
            if (!Transitions.CanIncident(inc.Status, next))
                throw new InvalidOperationException($"An incident cannot go from {inc.Status} to {next}.");

            var from = inc.Status;
            var amb = inc.AmbulanceId is int aid ? await db.Ambulances.FindAsync(aid) : null;
            string? warning = null;
            RouteResult? hospitalLeg = null;
            int? hospitalNode = null;

            switch (next)
            {
                case IncidentStatus.EnRoute:
                    if (amb is not null) amb.Status = AmbulanceStatus.EnRoute;
                    break;

                case IncidentStatus.OnScene:
                    if (amb is not null) { amb.Status = AmbulanceStatus.OnScene; amb.CurrentNodeId = inc.NodeId; }
                    break;

                case IncidentStatus.Transporting:
                    var (hospital, leg, fallback) = await ChooseHospitalAsync(inc.NodeId);   // DISP-04
                    if (hospital is not null)
                    {
                        inc.HospitalId = hospital.PoiId;
                        inc.BedTaken = hospital.BedsFree > 0;   // remember, so closing only returns a bed that was really taken
                        if (inc.BedTaken) hospital.BedsFree--;
                        hospitalLeg = leg;
                        hospitalNode = hospital.PoiId;
                        if (fallback)
                            warning = $"No hospital has free beds. {hospital.Name} is the nearest by road and was used. Please arrange extra capacity.";
                    }
                    else warning = "No hospital could be reached from the scene. Please direct the ambulance manually.";
                    if (amb is not null) amb.Status = AmbulanceStatus.Transporting;
                    break;

                case IncidentStatus.AtHospital:
                    if (amb is not null)
                    {
                        amb.Status = AmbulanceStatus.AtHospital;
                        if (inc.HospitalId is int hid) amb.CurrentNodeId = hid;
                    }
                    break;

                case IncidentStatus.Closed:
                    if (inc.BedTaken && inc.HospitalId is int closedHospitalId)
                    {
                        var h = await db.Hospitals.FindAsync(closedHospitalId);
                        if (h is not null) h.BedsFree = Math.Min(h.BedsTotal, h.BedsFree + 1);
                        inc.BedTaken = false;
                    }
                    if (amb is not null)
                    {
                        amb.Status = AmbulanceStatus.Available;
                        amb.CurrentNodeId = amb.StationNodeId;
                    }
                    break;
            }

            inc.Status = next;
            db.RecordStatus("Incident", inc.Id, from.ToString(), next.ToString(), clock.Now);
            await db.SaveChangesAsync();

            // vehicle movement (MAP-06): not critical, so a failure here is logged and never undoes the status change
            if (amb is not null)
            {
                await SafeAsync(async () =>
                {
                    if (next == IncidentStatus.Transporting && hospitalLeg is { Found: true } && hospitalNode is int hn)
                        await routes.UpsertAsync("Ambulance", amb.Id, hospitalLeg.Path, new[] { (hn, hospitalLeg.Path.Count - 1) });
                    else if (next is IncidentStatus.OnScene or IncidentStatus.AtHospital or IncidentStatus.Closed
                             || next == IncidentStatus.Transporting)
                        await routes.RemoveAsync("Ambulance", amb.Id);
                });
            }

            if (next == IncidentStatus.Closed) await AssignWaitingCoreAsync();   // A-13: waiting incidents get the freed unit
            return new AdvanceResult(warning);
        }
        finally { engine.WriteGate.Release(); }
    }

    // ---- internals (call only while holding WriteGate) ----

    private async Task SafeAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { log.LogError(ex, "Vehicle route update failed; the incident itself is unaffected."); }
    }

    private async Task<AssignResult?> TryAssignCoreAsync(Incident inc)
    {
        if (inc.AmbulanceId is not null || inc.Status != IncidentStatus.Reported) return null;

        var free = await db.Ambulances.Where(a => a.Status == AmbulanceStatus.Available).ToListAsync();
        if (free.Count == 0) return null;                                          // stays "Waiting for unit"

        var byNode = free.GroupBy(a => a.CurrentNodeId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Id).First());
        var found = finder.FindNearest(engine.Graph, inc.NodeId, byNode.ContainsKey);   // DISP-02
        if (!found.Found) return null;

        var amb = byNode[found.Path[^1]];
        var toScene = found.Path.Reverse().ToList();                               // roads are two-way (A-2)

        amb.Status = AmbulanceStatus.Assigned;
        inc.AmbulanceId = amb.Id;
        inc.Status = IncidentStatus.Assigned;
        db.RecordStatus("Incident", inc.Id, "Reported", "Assigned", clock.Now);
        await db.SaveChangesAsync();

        await SafeAsync(() => routes.UpsertAsync("Ambulance", amb.Id, toScene, new[] { (inc.NodeId, toScene.Count - 1) }));
        return new AssignResult(amb, toScene, found.Distance, found.EtaSeconds);
    }

    private async Task AssignWaitingCoreAsync()
    {
        var waiting = await db.Incidents.Where(i => i.Status == IncidentStatus.Reported).ToListAsync();
        var heap = new MinHeap<Incident>(QueueOrder.Instance);
        foreach (var w in waiting) heap.Push(w);
        while (heap.TryPop(out var next))
        {
            // stop only when no unit is free; an unreachable incident must not block the ones behind it
            if (!await db.Ambulances.AnyAsync(a => a.Status == AmbulanceStatus.Available)) break;
            await TryAssignCoreAsync(next);
        }
    }

    /// <summary>SPATIAL-03 + DISP-04: nearest hospital by road with free beds; if none has beds, the nearest overall (A-13).</summary>
    private async Task<(Hospital? Hospital, RouteResult Route, bool Fallback)> ChooseHospitalAsync(int sceneNode)
    {
        var all = await db.Hospitals.ToListAsync();
        if (all.Count == 0) return (null, RouteResult.NoRoute, false);
        var byId = all.ToDictionary(h => h.PoiId);

        var withBeds = SpatialQueries.NearestByRoad(engine.Graph, spatial.Hospitals, router, sceneNode,
            n => byId.TryGetValue(n.Id, out var h) && h.BedsFree > 0);
        if (withBeds.Target is not null) return (byId[withBeds.Target.Id], withBeds.Route, false);

        var anyHospital = SpatialQueries.NearestByRoad(engine.Graph, spatial.Hospitals, router, sceneNode, n => byId.ContainsKey(n.Id));
        return anyHospital.Target is not null
            ? (byId[anyHospital.Target.Id], anyHospital.Route, true)
            : (null, RouteResult.NoRoute, false);
    }
}