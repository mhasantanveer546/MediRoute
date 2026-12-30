using MediRoute.Services;
using MediRoute.Services.Data;

namespace MediRoute.Tests;

/// <summary>ORD-02 / DISP-03: only legal state transitions (Appendix C).</summary>
public class TransitionTests
{
    [Theory]
    [InlineData(OrderStatus.Placed, OrderStatus.Assigned, true)]
    [InlineData(OrderStatus.Placed, OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.Placed, OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Assigned, OrderStatus.OutForDelivery, true)]
    [InlineData(OrderStatus.OutForDelivery, OrderStatus.Delivered, true)]
    [InlineData(OrderStatus.OutForDelivery, OrderStatus.Failed, true)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Placed, false)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Assigned, false)]
    public void OrderTransitions(OrderStatus from, OrderStatus to, bool legal)
        => Assert.Equal(legal, Transitions.CanOrder(from, to));

    [Theory]
    [InlineData(IncidentStatus.Reported, IncidentStatus.Assigned, true)]
    [InlineData(IncidentStatus.Assigned, IncidentStatus.EnRoute, true)]
    [InlineData(IncidentStatus.Assigned, IncidentStatus.Closed, true)]
    [InlineData(IncidentStatus.Transporting, IncidentStatus.Closed, false)]
    [InlineData(IncidentStatus.AtHospital, IncidentStatus.Closed, true)]
    [InlineData(IncidentStatus.Closed, IncidentStatus.Reported, false)]
    public void IncidentTransitions(IncidentStatus from, IncidentStatus to, bool legal)
        => Assert.Equal(legal, Transitions.CanIncident(from, to));
}
