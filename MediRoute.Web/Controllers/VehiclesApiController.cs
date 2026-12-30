using MediRoute.Services;
using MediRoute.Services.Data;
using MediRoute.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediRoute.Web.Controllers;

public sealed record SimulationSpeedRequest(double Speed);

/// <summary>MAP-06: vehicle positions come from the server's simulation clock (A-9). The browser only animates between polls.</summary>
[ApiController]
[Route("api")]
public class VehiclesApiController(IVehicleService vehicles) : ControllerBase
{
    [HttpGet("vehicles")]
    [Authorize(Roles = Roles.Dispatcher + "," + Roles.Admin)]
    public async Task<IActionResult> All() => Ok(await vehicles.GetAllAsync());

    [HttpGet("vehicles/mine")]
    [Authorize(Roles = Roles.Rider)]
    public async Task<IActionResult> Mine() => Ok(await vehicles.GetForRiderUserAsync(User.GetUserId()));

    [HttpGet("tracking/orders/{id:int}")]
    [Authorize(Roles = Roles.Customer)]
    public async Task<IActionResult> Track(int id)
    {
        var tracking = await vehicles.GetOrderTrackingAsync(User.GetUserId(), id);
        return tracking is null ? NotFound(new { error = "Order not found." }) : Ok(tracking);
    }

    [HttpGet("simulation")]
    [Authorize]
    public IActionResult Simulation() => Ok(new { speed = vehicles.SimulationSpeed });

    [HttpPost("simulation/speed")]
    [Authorize(Roles = Roles.Dispatcher + "," + Roles.Admin)]
    [Consumes("application/json")]
    public IActionResult SetSpeed([FromBody] SimulationSpeedRequest request)
    {
        try
        {
            vehicles.SetSimulationSpeed(request.Speed);
            return Ok(new { speed = vehicles.SimulationSpeed });
        }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }
}
