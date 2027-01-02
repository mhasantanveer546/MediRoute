using MediRoute.Services;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MediRoute.Web.Controllers;

[AllowAnonymous]   // AUTH-02: emergency endpoints allow guests
public class EmergencyController(IEmergencyService emergency, IDataProtectionProvider protection) : Controller
{
    // A guest can only cancel the incident whose token they were given when reporting it.
    private readonly IDataProtector _cancelTokens = protection.CreateProtector("MediRoute.EmergencyCancel");

    public IActionResult Index() => View();   // EMG-01..03

    [HttpPost("/api/emergency"), EnableRateLimiting("emergency")]   // EMG-04, rate limited per IP (DATA-02)
    public async Task<IActionResult> Report([FromBody] EmergencyReport report)
    {
        try
        {
            var r = await emergency.ReportAsync(report);
            return Ok(new
            {
                r.IncidentId, r.AmbulanceId, r.AmbulanceName, r.EtaSeconds, r.Status, r.Route,
                CancelToken = _cancelTokens.Protect(r.IncidentId.ToString())
            });
        }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("/api/emergency/{id:int}/cancel")]   // EMG-05
    public async Task<IActionResult> Cancel(int id, [FromHeader(Name = "X-Cancel-Token")] string? token)
    {
        if (!OwnsIncident(id, token)) return BadRequest(new { error = "This report cannot be cancelled from here." });
        try { await emergency.CancelAsync(id); return NoContent(); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    private bool OwnsIncident(int id, string? token)
    {
        if (string.IsNullOrEmpty(token)) return false;
        try { return _cancelTokens.Unprotect(token) == id.ToString(); }
        catch (CryptographicException) { return false; }
    }
}