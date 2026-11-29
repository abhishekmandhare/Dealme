namespace DealMe.Api.Controllers;

using DealMe.Infrastructure.Services.HomeLab;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// Home-lab control surface for the iOS app: Pi-hole blocking, TrueNAS storage/system/alerts/apps.
/// Protected by HomeLabApiKeyMiddleware (DEALME_API_KEY).
/// </summary>
[ApiController]
[Route("api/system")]
public class SystemController(PiholeClient pihole, TrueNasClient truenas, ILogger<SystemController> logger)
    : ControllerBase
{
    /// <summary>Everything the iOS Home tab needs in one call. Each section fails independently.</summary>
    [HttpGet("overview")]
    public async Task<IActionResult> Overview(CancellationToken ct)
    {
        var piholeTask = Try("pihole", pihole.IsConfigured, () => pihole.GetStatusAsync(ct));
        var storageTask = Try("storage", truenas.IsConfigured, () => truenas.GetStorageAsync(ct));
        var systemTask = Try("system", truenas.IsConfigured, () => truenas.GetSystemInfoAsync(ct));
        var alertsTask = Try("alerts", truenas.IsConfigured, () => truenas.GetAlertsAsync(ct));
        await Task.WhenAll(piholeTask, storageTask, systemTask, alertsTask);

        return Ok(new
        {
            pihole = piholeTask.Result,
            storage = storageTask.Result,
            system = systemTask.Result,
            alerts = alertsTask.Result
        });
    }

    [HttpGet("pihole")]
    public Task<IActionResult> GetPihole(CancellationToken ct) =>
        Run(pihole.IsConfigured, "PIHOLE_URL", async () => Ok(await pihole.GetStatusAsync(ct)));

    public sealed record SetPiholeRequest(bool Enabled, int? Minutes);

    /// <summary>Turn ad blocking on/off. When turning off, Minutes (1–1440) re-enables it automatically.</summary>
    [HttpPost("pihole")]
    public Task<IActionResult> SetPihole([FromBody] SetPiholeRequest req, CancellationToken ct)
    {
        if (req.Minutes is < 1 or > 1440)
            return Task.FromResult<IActionResult>(BadRequest(new { error = "Minutes must be between 1 and 1440." }));
        return Run(pihole.IsConfigured, "PIHOLE_URL",
            async () => Ok(await pihole.SetBlockingAsync(req.Enabled, req.Minutes, CancellationToken.None)));
    }

    [HttpGet("storage")]
    public Task<IActionResult> GetStorage(CancellationToken ct) =>
        Run(truenas.IsConfigured, "TRUENAS_URL/TRUENAS_API_KEY", async () => Ok(await truenas.GetStorageAsync(ct)));

    [HttpGet("info")]
    public Task<IActionResult> GetInfo(CancellationToken ct) =>
        Run(truenas.IsConfigured, "TRUENAS_URL/TRUENAS_API_KEY", async () => Ok(await truenas.GetSystemInfoAsync(ct)));

    [HttpGet("alerts")]
    public Task<IActionResult> GetAlerts(CancellationToken ct) =>
        Run(truenas.IsConfigured, "TRUENAS_URL/TRUENAS_API_KEY", async () => Ok(await truenas.GetAlertsAsync(ct)));

    [HttpGet("apps")]
    public Task<IActionResult> GetApps(CancellationToken ct) =>
        Run(truenas.IsConfigured, "TRUENAS_URL/TRUENAS_API_KEY", async () => Ok(await truenas.GetAppsAsync(ct)));

    [HttpPost("apps/{name}/start")]
    public Task<IActionResult> StartApp(string name) =>
        Run(truenas.IsConfigured, "TRUENAS_URL/TRUENAS_API_KEY", async () =>
        {
            await truenas.SetAppRunningAsync(name, true, CancellationToken.None);
            return Accepted(new { app = name, action = "start" });
        });

    [HttpPost("apps/{name}/stop")]
    public Task<IActionResult> StopApp(string name) =>
        Run(truenas.IsConfigured, "TRUENAS_URL/TRUENAS_API_KEY", async () =>
        {
            await truenas.SetAppRunningAsync(name, false, CancellationToken.None);
            return Accepted(new { app = name, action = "stop" });
        });

    private async Task<IActionResult> Run(bool configured, string setting, Func<Task<IActionResult>> action)
    {
        if (!configured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = $"{setting} is not configured." });
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is HttpRequestException or TrueNasRpcException or InvalidOperationException
                                       or System.Net.WebSockets.WebSocketException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Home-lab call failed");
            return StatusCode(StatusCodes.Status502BadGateway, new { error = ex.Message });
        }
    }

    private async Task<object> Try<T>(string section, bool configured, Func<Task<T>> fetch)
    {
        if (!configured) return new { error = "not configured" };
        try
        {
            return (await fetch())!;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Overview section {Section} failed", section);
            return new { error = ex.Message };
        }
    }
}
