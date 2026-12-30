using MediRoute.Engine.StateMachines;
using MediRoute.Services.Data;

namespace MediRoute.Services;

/// <summary>Legal status changes (ORD-02, DISP-03), defined once with the engine's own state machine.</summary>
public static class Transitions
{
    private static readonly StateMachine<OrderStatus> Orders = new StateMachine<OrderStatus>()
        .Allow(OrderStatus.Placed, OrderStatus.Assigned, OrderStatus.Cancelled)
        .Allow(OrderStatus.Assigned, OrderStatus.OutForDelivery, OrderStatus.Cancelled)
        .Allow(OrderStatus.OutForDelivery, OrderStatus.Delivered, OrderStatus.Failed);

    private static readonly StateMachine<IncidentStatus> Incidents = new StateMachine<IncidentStatus>()
        .Allow(IncidentStatus.Reported, IncidentStatus.Assigned, IncidentStatus.Closed)
        .Allow(IncidentStatus.Assigned, IncidentStatus.EnRoute, IncidentStatus.Closed)
        .Allow(IncidentStatus.EnRoute, IncidentStatus.OnScene, IncidentStatus.Closed)
        .Allow(IncidentStatus.OnScene, IncidentStatus.Transporting, IncidentStatus.Closed)
        .Allow(IncidentStatus.Transporting, IncidentStatus.AtHospital)
        .Allow(IncidentStatus.AtHospital, IncidentStatus.Closed);

    public static bool CanOrder(OrderStatus from, OrderStatus to) => Orders.CanTransition(from, to);

    public static IReadOnlyList<IncidentStatus> NextIncident(IncidentStatus from) => Incidents.NextStates(from);

    public static bool CanIncident(IncidentStatus from, IncidentStatus to) => Incidents.CanTransition(from, to);
}
