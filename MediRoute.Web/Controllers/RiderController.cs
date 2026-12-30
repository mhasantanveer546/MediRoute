using MediRoute.Services;
using MediRoute.Services.Data;
using MediRoute.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediRoute.Web.Controllers;

[Authorize(Roles = Roles.Rider)]
public class RiderController(IDeliveryService delivery) : Controller
{
    public async Task<IActionResult> Index() => View(await delivery.GetRiderPlanAsync(User.GetUserId()));   // DEL-03

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Start() => Run(() => delivery.StartTripAsync(User.GetUserId()));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Mark(int orderId, bool delivered, string? reason)
        => Run(() => delivery.MarkStopAsync(User.GetUserId(), orderId, delivered, reason));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SetStatus(RiderStatus status)
        => Run(() => delivery.SetStatusAsync(User.GetUserId(), status));

    private async Task<IActionResult> Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }
}
