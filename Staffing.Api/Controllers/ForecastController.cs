using Microsoft.AspNetCore.Mvc;
using Staffing.Infrastructure.Forecasting;

namespace Staffing.Api.Controllers;

[ApiController]
[Route("api/forecast")]
public sealed class ForecastController : ControllerBase
{
    private readonly ForecastService _svc;
    private readonly IHostEnvironment _env;

    public ForecastController(ForecastService svc, IHostEnvironment env)
    {
        _svc = svc;
        _env = env;
    }

    [HttpGet("config-check")]
    public IActionResult ConfigCheck()
    {
        var rolesPath = Path.Combine(_env.ContentRootPath, "App_Data", "forecast_roles.json");
        var exists = System.IO.File.Exists(rolesPath);
        var raw = exists ? System.IO.File.ReadAllText(rolesPath) : null;

        ForecastRolesConfig? cfg = null;
        string? error = null;

        try
        {
            if (exists)
                cfg = ForecastRolesLoader.Load(rolesPath);
        }
        catch (Exception ex)
        {
            error = ex.ToString();
        }

        return Ok(new
        {
            ContentRootPath = _env.ContentRootPath,
            RolesPath = rolesPath,
            Exists = exists,
            Raw = raw,
            Parsed = cfg is null
                ? null
                : new
                {
                    Staff = cfg.Roles.Staff,
                    Headcount = cfg.Roles.Headcount,
                    Hire = cfg.Roles.Hire,
                    Outflow = cfg.Roles.Outflow,
                    Replenishment = cfg.Roles.Replenishment
                },
            Error = error
        });
    }

    [HttpGet("run")]
    public Task<IActionResult> RunGet(
        [FromQuery] long importId,
        [FromQuery] int horizonMonths = 6,
        [FromQuery] int hirePercent = 100,
        [FromQuery] int outflowPercent = 100,
        [FromQuery] int replenishmentPercent = 100,
        [FromQuery] bool includePoints = false,
        CancellationToken ct = default)
    {
        return RunCore(importId, horizonMonths, hirePercent, outflowPercent, replenishmentPercent, includePoints, ct);
    }

    [HttpPost("run")]
    public Task<IActionResult> RunPost(
        [FromQuery] long importId,
        [FromQuery] int horizonMonths = 6,
        [FromQuery] int hirePercent = 100,
        [FromQuery] int outflowPercent = 100,
        [FromQuery] int replenishmentPercent = 100,
        [FromQuery] bool includePoints = false,
        CancellationToken ct = default)
    {
        return RunCore(importId, horizonMonths, hirePercent, outflowPercent, replenishmentPercent, includePoints, ct);
    }

    private async Task<IActionResult> RunCore(
    long importId,
    int horizonMonths,
    int hirePercent,
    int outflowPercent,
    int replenishmentPercent,
    bool includePoints,
    CancellationToken ct)
    {
        horizonMonths = Math.Clamp(horizonMonths, 1, 24);
        hirePercent = Math.Clamp(hirePercent, 0, 500);
        outflowPercent = Math.Clamp(outflowPercent, 0, 500);
        replenishmentPercent = Math.Clamp(replenishmentPercent, 0, 500);

        var hireFactor = hirePercent / 100m;
        var outflowFactor = outflowPercent / 100m;
        var replenishmentFactor = replenishmentPercent / 100m;

        var rolesPath = Path.Combine(_env.ContentRootPath, "App_Data", "forecast_roles.json");

        try
        {
            var result = await _svc.RunAsync(
                importId,
                horizonMonths,
                rolesPath,
                hireFactor,
                outflowFactor,
                replenishmentFactor,
                ct);

            object? points = null;

            if (includePoints)
            {
                points = result.Points.Select(x => new
                {
                    x.DivisionId,
                    x.PositionId,
                    x.MetricKey,
                    Unit = x.Unit.ToString(),
                    ForecastDate = x.ForecastDate.ToString("yyyy-MM-dd"),
                    x.ForecastValue
                }).ToList();
            }

            return Ok(new
            {
                importId,
                BaseMonth = result.BaseMonth.ToString("yyyy-MM-dd"),
                HorizonMonths = result.HorizonMonths,
                SeriesProcessed = result.SeriesProcessed,
                PointsGenerated = result.PointsGenerated,
                Scenario = new
                {
                    hirePercent,
                    outflowPercent,
                    replenishmentPercent,
                    hireFactor,
                    outflowFactor,
                    replenishmentFactor
                },
                MonthlyTotals = result.MonthlyTotals.Select(x => new
                {
                    ForecastDate = x.ForecastDate.ToString("yyyy-MM-dd"),
                    x.StaffTotal,
                    x.HeadcountTotal,
                    x.HireTotal,
                    x.OutflowTotal,
                    x.ReplenishmentTotal,
                    x.StaffingPct
                }).ToList(),
                WarningsCount = result.Warnings.Count,
                ErrorsCount = result.Errors.Count,
                Warnings = result.Warnings.Take(100).ToList(),
                Errors = result.Errors.Take(100).ToList(),
                Points = points
            });
        }
        catch (FileNotFoundException ex)
        {
            return NotFound(new
            {
                message = ex.Message,
                rolesPath
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new
            {
                message = ex.Message,
                rolesPath
            });
        }
    }
}