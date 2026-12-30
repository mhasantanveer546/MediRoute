using MediRoute.Engine.Graphs;
using MediRoute.Services;
using MediRoute.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Features;

namespace MediRoute.Web.Controllers;

[AllowAnonymous]
public class HomeController(EngineState engine) : Controller
{
    public IActionResult Index()
    {
        var nodes = engine.Graph.Nodes.ToList();
        var model = new HomeViewModel
        {
            Hospitals = nodes.Count(n => n.Type == NodeType.Hospital),
            Pharmacies = nodes.Count(n => n.Type == NodeType.Pharmacy),
            Junctions = nodes.Count,
            RoadSegments = engine.Graph.EdgeCount
        };
        if (nodes.Count > 1)
        {
            var midLat = (nodes.Max(n => n.Lat) + nodes.Min(n => n.Lat)) / 2;
            var widthKm = (nodes.Max(n => n.Lon) - nodes.Min(n => n.Lon)) * 111.32 * Math.Cos(midLat * Math.PI / 180);
            var heightKm = (nodes.Max(n => n.Lat) - nodes.Min(n => n.Lat)) * 110.57;
            model.AreaKm2 = (int)Math.Round(widthKm * heightKm);
        }
        return View(model);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        var feature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        if (feature?.Path.StartsWith("/api", StringComparison.OrdinalIgnoreCase) == true)
            return Problem(title: "Something went wrong. Please try again.", statusCode: 500);
        Response.StatusCode = 500;
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int code)
    {
        var original = HttpContext.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath ?? "";
        if (original.StartsWith("/api", StringComparison.OrdinalIgnoreCase)) return StatusCode(code);
        Response.StatusCode = code;
        return View(code);
    }
}
