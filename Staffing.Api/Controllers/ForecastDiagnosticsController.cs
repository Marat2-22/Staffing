using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Staffing.Infrastructure.Forecasting;
using Staffing.Infrastructure.Persistence;

namespace Staffing.Api.Controllers;

[ApiController]
[Route("api/forecast-diagnostics")]
public sealed class ForecastDiagnosticsController : ControllerBase
{
    private readonly StaffingDbContext _db;
    private readonly IHostEnvironment _env;

    public ForecastDiagnosticsController(StaffingDbContext db, IHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    [HttpGet("import-profile")]
    public async Task<IActionResult> GetImportProfile(
        [FromQuery] long importId,
        CancellationToken ct = default)
    {
        var import = await _db.ReportImports
            .AsNoTracking()
            .Where(x => x.Id == importId)
            .Select(x => new ImportRow(
                x.Id,
                x.PositionId,
                x.Position.Name,
                x.ReportDate,
                x.TemplateVersion,
                x.Status.ToString(),
                x.SourceFileName))
            .FirstOrDefaultAsync(ct);

        if (import is null)
            return NotFound(new { message = $"Import id={importId} not found" });

        var baseMonth = new DateOnly(import.ReportDate.Year, import.ReportDate.Month, 1);
        var nextMonth = baseMonth.AddMonths(1);

        var metrics = await _db.StaffingMetrics
            .AsNoTracking()
            .Where(x =>
                x.ImportId == importId &&
                x.MetricDate >= baseMonth &&
                x.MetricDate < nextMonth)
            .Select(x => new MetricRow(
                x.DivisionId,
                x.PositionId,
                x.MetricKey,
                x.MetricValue,
                x.MetricUnit.ToString(),
                x.MetricDate))
            .ToListAsync(ct);

        var rolesPath = Path.Combine(_env.ContentRootPath, "App_Data", "forecast_roles.json");
        var cfg = ForecastRolesLoader.Load(rolesPath);

        var availableKeys = metrics
            .Select(x => x.MetricKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToList();

        var availableSet = availableKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var metricKeysSummary = metrics
            .GroupBy(x => x.MetricKey, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key)
            .Select(g => new MetricKeySummary(
                g.Key,
                g.Count(),
                g.Select(x => x.DivisionId).Distinct().Count(),
                g.Select(x => x.PositionId).Distinct().Count(),
                g.Min(x => x.MetricValue),
                g.Max(x => x.MetricValue)))
            .ToList();

        return Ok(new
        {
            Import = new
            {
                import.Id,
                import.PositionId,
                import.PositionName,
                ReportDate = import.ReportDate.ToString("yyyy-MM-dd"),
                import.TemplateVersion,
                import.Status,
                import.SourceFileName
            },
            BaseMonth = baseMonth.ToString("yyyy-MM-dd"),
            RolesPath = rolesPath,
            MetricsRowsCount = metrics.Count,
            DistinctMetricKeys = availableKeys.Count,

            RoleMatches = new
            {
                Staff = BuildRoleMatches(cfg.Roles.Staff, availableSet),
                Headcount = BuildRoleMatches(cfg.Roles.Headcount, availableSet),
                Hire = BuildRoleMatches(cfg.Roles.Hire, availableSet),
                Outflow = BuildRoleMatches(cfg.Roles.Outflow, availableSet),
                Replenishment = BuildRoleMatches(cfg.Roles.Replenishment, availableSet)
            },

            AvailableMetricKeys = availableKeys,
            MetricKeysSummary = metricKeysSummary
        });
    }

    private static List<RoleMatch> BuildRoleMatches(
        IEnumerable<string> keys,
        HashSet<string> availableSet)
    {
        return keys
            .Select(k => new RoleMatch(k, availableSet.Contains(k)))
            .ToList();
    }

    private sealed record ImportRow(
        long Id,
        long PositionId,
        string PositionName,
        DateOnly ReportDate,
        string TemplateVersion,
        string Status,
        string SourceFileName);

    private sealed record MetricRow(
        long DivisionId,
        long PositionId,
        string MetricKey,
        decimal MetricValue,
        string MetricUnit,
        DateOnly MetricDate);

    private sealed record MetricKeySummary(
        string MetricKey,
        int RowsCount,
        int DivisionsCount,
        int PositionsCount,
        decimal MinValue,
        decimal MaxValue);

    private sealed record RoleMatch(
        string Key,
        bool Exists);
}