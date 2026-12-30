using MediRoute.Services.Data;

namespace MediRoute.Services;

// ---- Emergency / dispatch ----
public record EmergencyReport(int NodeId, string Type, int Severity);

/// <summary>Route is a list of [lon, lat] points to draw on the map.</summary>
public record IncidentResult(int IncidentId, int? AmbulanceId, string? AmbulanceName, double? EtaSeconds, string Status, IReadOnlyList<double[]>? Route);

public record AssignResult(Ambulance Ambulance, IReadOnlyList<int> Path, double Distance, double EtaSeconds);

public record IncidentView(
    int Id, string Type, int Severity, IncidentStatus Status,
    string? AmbulanceName, string? HospitalName,
    double Lat, double Lon, DateTime CreatedAt,
    IReadOnlyList<double[]>? Route, double? EtaSeconds);

// ---- Inventory / orders ----
public record StockRow(int MedicineId, string Name, string Category, decimal Price, int Stock, DateTime? NextExpiry);
public record BatchRow(int Id, int MedicineId, string MedicineName, string BatchNo, DateTime Expiry, int Quantity, bool NearExpiry, bool Expired);
public record RecallRow(int OrderId, int CustomerId, string CustomerName, string OrderStatus, int Quantity, bool Released);

public record OrderLineInput(int MedicineId, int Quantity);
public record PlaceOrderRequest(int CustomerId, int DeliveryNodeId, bool Urgent, IReadOnlyList<OrderLineInput> Items);
public record PlaceOrderResult(bool Success, int? OrderId, string? Error);

public record OrderView(
    int Id, string CustomerName, OrderStatus Status, OrderPriority Priority, DateTime CreatedAt,
    int DeliveryNodeId, double Lat, double Lon, string Items, string? RiderName, string? FailureReason);

// ---- Vehicles on the map (MAP-06) ----
/// <summary>One moving vehicle. Route holds the remaining [lon, lat] points from its current position.</summary>
public record VehicleSnapshot(
    string Type, int Id, string Name, double Lat, double Lon, bool Finished,
    double RemainingMeters, double EtaSeconds, double SpeedMetersPerSecond, IReadOnlyList<double[]> Route);

public record VehicleFeed(double SimulationSpeed, DateTime ServerTime, IReadOnlyList<VehicleSnapshot> Vehicles);

public record OrderTracking(
    int OrderId, string Status, bool Tracked, double? EtaToStopSeconds, string Message, VehicleFeed Feed);

// ---- Roads (MAP-05) ----
public record RoadRow(int EdgeId, string? Name, string Status);
public record RoadChangeResult(int EdgeId, string Status, int RoutesRerouted, int RoutesWithoutAlternative);

// ---- Delivery ----
public record AdvanceResult(string? Warning);
public record DispatchResult(int OrdersAssigned, string? RiderName, string? Message);
public record RiderStop(int Sequence, int OrderId, int NodeId, double Lat, double Lon, string Status, string Priority);
public record RiderPlan(
    int RiderId, RiderStatus Status, IReadOnlyList<RiderStop> Stops, IReadOnlyList<double[]> Route,
    double DistanceMeters, double EtaSeconds, bool CanStart);

// ---- Dashboard ----
public record FleetRow(string Name, string Kind, string Status);
public record HospitalLoad(string Name, int BedsFree, int BedsTotal);
public record ActivityDay(DateTime Date, int OrderEvents, int IncidentEvents);
public record DashboardCounts(
    int ActiveOrders, int WaitingOrders, int ActiveIncidents, int WaitingIncidents,
    int AvailableRiders, int AvailableAmbulances, int NearExpiryBatches,
    IReadOnlyList<HospitalLoad> Hospitals, IReadOnlyList<FleetRow> Fleet,
    IReadOnlyList<ActivityDay> WeeklyActivity);
