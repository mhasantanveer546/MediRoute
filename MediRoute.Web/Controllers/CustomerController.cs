using MediRoute.Services;
using MediRoute.Services.Data;
using MediRoute.Web.Extensions;
using MediRoute.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediRoute.Web.Controllers;

[Authorize(Roles = Roles.Customer)]
public class CustomerController(IInventoryService inventory, IOrderService orders) : Controller
{
    // INV-02, INV-03, ORD-01: browse, search, sort and order
    public async Task<IActionResult> Index(string? q, string? sort)
        => View(new CatalogViewModel
        {
            Query = q,
            Sort = sort ?? "name",
            Rows = await inventory.GetCatalogAsync(q, sort)
        });

    // INV-02: autocomplete suggestions from the trie
    [HttpGet]
    public async Task<IActionResult> Suggest(string? q) => Json(await inventory.SuggestAsync(q));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PlaceOrder(int deliveryNodeId, bool urgent, Dictionary<int, int> qty)
    {
        var items = qty.Where(kv => kv.Value > 0).Select(kv => new OrderLineInput(kv.Key, kv.Value)).ToList();
        var result = await orders.PlaceOrderAsync(new PlaceOrderRequest(User.GetUserId(), deliveryNodeId, urgent, items));
        if (!result.Success)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = $"Order #{result.OrderId} placed.";
        return RedirectToAction(nameof(Orders));
    }

    // ORD-02: My Orders
    public async Task<IActionResult> Orders() => View(await orders.GetOrdersAsync(User.GetUserId()));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        try
        {
            await orders.CancelOwnOrderAsync(User.GetUserId(), id);
            TempData["Success"] = $"Order #{id} cancelled.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Orders));
    }
}
