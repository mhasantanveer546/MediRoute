using MediRoute.Engine.Graphs;

namespace MediRoute.Services.Data;

public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Role { get; set; } = Roles.Customer;
    public string PasswordHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public DateTime? LockedUntil { get; set; }
}

public class Medicine
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }
}

public class Batch
{
    public int Id { get; set; }
    public int MedicineId { get; set; }
    public string BatchNo { get; set; } = "";
    public DateTime Expiry { get; set; }
    public int Quantity { get; set; }
}

public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public OrderPriority Priority { get; set; }
    public OrderStatus Status { get; set; }
    public int DeliveryNodeId { get; set; }
    public int? RiderId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? FailureReason { get; set; }

    /// <summary>Position of this stop in the rider's optimised tour (DEL-02, DEL-04, DEL-05); 1 = first stop.</summary>
    public int? StopSequence { get; set; }
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int MedicineId { get; set; }
    public int Quantity { get; set; }
}

/// <summary>INV-04 / INV-05 / A-12. Indexed by BatchId for recall tracing.</summary>
public class Allocation
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int BatchId { get; set; }
    public int Quantity { get; set; }
    public bool Released { get; set; }
}

public class Rider
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Vehicle { get; set; } = "Bike";
    public int Capacity { get; set; } = 5;
    public RiderStatus Status { get; set; } = RiderStatus.Available;
    public int CurrentNodeId { get; set; }
}

public class Ambulance
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public AmbulanceStatus Status { get; set; } = AmbulanceStatus.Available;
    public int CurrentNodeId { get; set; }
    public int StationNodeId { get; set; }
}

public class Hospital
{
    /// <summary>Equals the node id of the hospital POI in nodes.json.</summary>
    public int PoiId { get; set; }
    public string Name { get; set; } = "";
    public string Specialties { get; set; } = "";
    public int BedsTotal { get; set; }
    public int BedsFree { get; set; }
}

public class Incident
{
    public int Id { get; set; }
    public string Type { get; set; } = "";
    public int Severity { get; set; }
    public int NodeId { get; set; }
    public IncidentStatus Status { get; set; }
    public int? AmbulanceId { get; set; }
    public int? HospitalId { get; set; }
    public bool BedTaken { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
}

/// <summary>MAP-05: dynamic edge state, keyed by edge id (A-10).</summary>
public class EdgeState
{
    public int EdgeId { get; set; }
    public EdgeStatus Status { get; set; }
}

/// <summary>A-9: server-side route for restart recovery. NodeList is comma-separated node ids.</summary>
public class ActiveRoute
{
    public int Id { get; set; }
    public string VehicleType { get; set; } = "";
    public int VehicleId { get; set; }
    public string NodeList { get; set; } = "";
    public DateTime StartTime { get; set; }

    /// <summary>Vehicle speed in metres per second of simulated time.</summary>
    public double Speed { get; set; }

    /// <summary>"node:index" pairs: the stops this route must still reach, and where each sits in <see cref="NodeList"/>. Used to re-route (ROUTE-04).</summary>
    public string? WaypointList { get; set; }
}

/// <summary>
/// Cheap hook for future KPI reports: write one row on every order/incident status change
/// (in the same code that applies the state machine transition).
/// </summary>
public class StatusHistory
{
    public int Id { get; set; }
    public string EntityType { get; set; } = "";   // "Order" or "Incident"
    public int EntityId { get; set; }
    public string OldStatus { get; set; } = "";
    public string NewStatus { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>Cheap hook for a future audit log page. See IAuditService.</summary>
public class AuditEntry
{
    public int Id { get; set; }
    public DateTime At { get; set; }
    public string UserName { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
}