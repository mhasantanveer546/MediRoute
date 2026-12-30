using MediRoute.Services;
using MediRoute.Services.Data;
using MediRoute.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediRoute.Web.Controllers;

[Authorize(Roles = Roles.Dispatcher + "," + Roles.Admin)]
public class DispatcherController(
    IDispatchService dispatch, IDeliveryService delivery, IDashboardService dashboard, IOrderService orders,
    IAuditService audit) : Controller
{
    // DISP-01, DASH-01
    public async Task<IActionResult> Index()
        => View(new DispatcherViewModel
        {
            Incidents = await dispatch.GetIncidentsAsync(),
            Orders = await orders.GetOrdersAsync(null, true),
            Counts = await dashboard.GetAsync()
        });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Advance(int id, IncidentStatus next)   // DISP-03
    {
        try
        {
            var result = await dispatch.AdvanceAsync(id, next);
            await audit.LogAsync(User.Identity?.Name, $"Incident -> {next}", $"Incident {id}");
            if (result.Warning is not null) TempData["Warning"] = result.Warning;   // DISP-04 / A-13: dispatcher is alerted
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignAmbulance(int id)   // A-13: retry for "Waiting for unit"
    {
        var result = await dispatch.TryAssignAmbulanceAsync(id);
        if (result is null) TempData["Error"] = "No ambulance is available yet.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Dispatch()   // DEL-01
    {
        var result = await delivery.DispatchAsync();
        await audit.LogAsync(User.Identity?.Name, "Dispatch riders", $"{result.OrdersAssigned} orders");
        if (result.OrdersAssigned > 0) TempData["Success"] = $"{result.OrdersAssigned} order(s) assigned to {result.RiderName}.";
        else TempData["Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }
}
