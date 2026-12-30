using MediRoute.Engine.Graphs;
using MediRoute.Services.Data;
using Microsoft.Extensions.Logging;

namespace MediRoute.Services;

public interface IEmergencyService
{
    Task<IncidentResult> ReportAsync(EmergencyReport report);   // EMG-04
    Task CancelAsync(int incidentId);                           // EMG-05
}

public sealed class EmergencyService(
    MediRouteDbContext db, EngineState engine, IDispatchService dispatch, ISimulationClock clock, ILogger<EmergencyService> log)
    : IEmergencyService
{
    public async Task<IncidentResult> ReportAsync(EmergencyReport report)
    {
        if (report is null) throw new ArgumentException("Send the emergency details (location, type and severity).");
        if (!engine.Graph.ContainsNode(report.NodeId))
            throw new ArgumentException("Unknown location. Tap a point on the map.");
        var type = Rules.EmergencyTypes.FirstOrDefault(t => t.Equals(report.Type?.Trim(), StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException("Choose a valid emergency type.");
        if (report.Severity is < 1 or > 3)
            throw new ArgumentException("Severity must be between 1 and 3.");

        var incident = new Incident
        {
            Type = type,
            Severity = report.Severity,
            NodeId = report.NodeId,
            Status = IncidentStatus.Reported,
            CreatedAt = clock.Now
        };
        db.Incidents.Add(incident);
        await db.SaveChangesAsync();
        db.RecordStatus("Incident", incident.Id, "", "Reported", clock.Now);
        await db.SaveChangesAsync();

        AssignResult? assigned;
        try { assigned = await dispatch.TryAssignAmbulanceAsync(incident.Id); }
        catch (Exception ex)
        {
            // The report is already saved. If assignment fails, the incident waits and the dispatcher sees it: never lose an emergency.
            log.LogError(ex, "Ambulance assignment failed for incident {Incident}; it stays waiting.", incident.Id);
            db.ChangeTracker.Clear();
            assigned = null;
        }
        if (assigned is null)
            return new IncidentResult(incident.Id, null, null, null, "Waiting for unit", null);   // A-13

        return new IncidentResult(
            incident.Id, assigned.Ambulance.Id, assigned.Ambulance.Name, assigned.EtaSeconds, "Assigned",
            RouteGeometry.ToLonLat(engine.Graph, assigned.Path));
    }

    public async Task CancelAsync(int incidentId)
    {
        var incident = await db.Incidents.FindAsync(incidentId)
                       ?? throw new InvalidOperationException("Incident not found.");
        var window = TimeSpan.FromSeconds(15 * Math.Max(1.0, clock.Speed));
        if (clock.Now - incident.CreatedAt > window)
            throw new InvalidOperationException("The 15 second cancel window has closed.");

        incident.CancelledAt = clock.Now;
        await dispatch.AdvanceAsync(incidentId, IncidentStatus.Closed);   // frees the ambulance
    }
}
