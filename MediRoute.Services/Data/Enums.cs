namespace MediRoute.Services.Data;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Dispatcher = "Dispatcher";
    public const string Rider = "Rider";
    public const string Customer = "Customer";
}

public enum OrderPriority { Normal, Urgent }
public enum OrderStatus { Placed, Assigned, OutForDelivery, Delivered, Failed, Cancelled }
public enum RiderStatus { Available, Busy, Offline }
public enum AmbulanceStatus { Available, Assigned, EnRoute, OnScene, Transporting, AtHospital, Offline }
public enum IncidentStatus { Reported, Assigned, EnRoute, OnScene, Transporting, AtHospital, Closed }
