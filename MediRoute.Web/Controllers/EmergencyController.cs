using MediRoute.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MediRoute.Web.Controllers;

[AllowAnonymous]   // AUTH-02: emergency endpoints allow guests
public class EmergencyController(IEmergencyService emergency) : Controller
{
    public IActionResult Index() => View();   // EMG-01..03

    [HttpPost("/api/emergency"), EnableRateLimiting("emergency")]   // EMG-04, rate limited per IP (DATA-02)
    public async Task<IActionResult> Report([FromBody] EmergencyReport report)
    {
        try { return Ok(await emergency.ReportAsync(report)); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("/api/emergency/{id:int}/cancel")]   // EMG-05
    public async Task<IActionResult> Cancel(int id)
    {
        try { await emergency.CancelAsync(id); return NoContent(); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }
}
