using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Staffing.Domain.Enums;
using Staffing.Infrastructure.Persistence;

namespace Staffing.Api.Controllers;

[ApiController]
[Route("api/analytics")]
public sealed class AnalyticsController : ControllerBase
{
    private static readonly string[] HeadcountKeys =
    [
        "headcount_list_with_io",
        "headcount_list",
        "need_nov_actual_headcount"
    ];

    private static readonly string[] NeedKeys =
    [
        "need_nov_actual_need_count",
        "tech_need_oper_fpkop",
        "tech_need_oper_fpkop_norm",
        "staffing_01052025_oper_need",
        "tech_need_plan_fpks"
    ];

    private static readonly string[] StaffingPctKeys =
    [
        "need_nov_staffing_pct",
        "tech_need_aug_oper_staffing_pct",
        "tech_need_aug_oper_norm_staffing_pct",
        "staffing_01052025_oper_pct",
        "staffing_to_staff_list_total_pct"
    ];

    private static readonly string[] DeficitKeys =
    [
        "deficit_to_oper_need"
    ];

    private readonly StaffingDbContext _db;

    public AnalyticsController(StaffingDbContext db)
    {
        _db = db;
    }

    // GET /api/analytics/summary?importId=15
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary([FromQuery] long importId, CancellationToken ct = default)
    {
        var import = await _db.ReportImports
            .AsNoTracking()
            .Where(x => x.Id == importId)
            .Select(x => new
            {
                x.Id,
                PositionName = x.Position.Name,
                ReportDate = x.ReportDate.ToString("yyyy-MM-dd"),
                Status = x.Status.ToString()
            })
            .FirstOrDefaultAsync(ct);

        if (import is null)
            return NotFound(new { message = $"Import id={importId} not found" });

        var metrics = await LoadMetricsAsync(importId, ct);
        var divisionRows = BuildDivisionRows(metrics);

        var metricsCount = await _db.StaffingMetrics
            .AsNoTracking()
            .CountAsync(x => x.ImportId == importId, ct);

        var warningsCount = await _db.ImportIssues
            .AsNoTracking()
            .CountAsync(x => x.ImportId == importId && x.Severity == ImportIssueSeverity.Warning, ct);

        var errorsCount = await _db.ImportIssues
            .AsNoTracking()
            .CountAsync(x => x.ImportId == importId && x.Severity == ImportIssueSeverity.Error, ct);

        var unmappedCount = await _db.UnmappedColumns
            .AsNoTracking()
            .CountAsync(x => x.ImportId == importId, ct);

        var totalHeadcount = divisionRows.Sum(x => x.Headcount ?? 0m);
        var totalNeed = divisionRows.Sum(x => x.Need ?? 0m);
        var totalDeficit = divisionRows.Sum(x => x.Deficit);

        var overallStaffingPct = totalNeed > 0m
            ? Math.Round(totalHeadcount / totalNeed * 100m, 2)
            : (decimal?)null;

        var latestMetricDate = metrics.Count == 0
            ? null
            : metrics.Max(x => x.MetricDate).ToString("yyyy-MM-dd");

        return Ok(new
        {
            importId = import.Id,
            import.PositionName,
            import.ReportDate,
            import.Status,
            metricsCount,
            divisionsCount = divisionRows.Count,
            warningsCount,
            errorsCount,
            unmappedCount,
            totalHeadcount = Math.Round(totalHeadcount, 2),
            totalNeed = Math.Round(totalNeed, 2),
            totalDeficit = Math.Round(totalDeficit, 2),
            overallStaffingPct,
            latestMetricDate
        });
    }

    // GET /api/analytics/divisions?importId=15&take=30
    [HttpGet("divisions")]
    public async Task<IActionResult> GetDivisions(
        [FromQuery] long importId,
        [FromQuery] int take = 30,
        CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 500);

        var importExists = await _db.ReportImports
            .AsNoTracking()
            .AnyAsync(x => x.Id == importId, ct);

        if (!importExists)
            return NotFound(new { message = $"Import id={importId} not found" });

        var metrics = await LoadMetricsAsync(importId, ct);

        var allRows = BuildDivisionRows(metrics)
            .OrderByDescending(x => x.Deficit)
            .ThenBy(x => x.StaffingPct ?? decimal.MaxValue)
            .ThenBy(x => x.DivisionName)
            .ToList();

        var rows = allRows
            .Take(take)
            .Select(x => new
            {
                x.DivisionId,
                x.DivisionName,
                x.Headcount,
                x.HeadcountKey,
                x.Need,
                x.NeedKey,
                x.Deficit,
                x.StaffingPct,
                x.StaffingPctKey,
                LatestMetricDate = x.LatestMetricDate.ToString("yyyy-MM-dd")
            })
            .ToList();

        return Ok(new
        {
            importId,
            total = allRows.Count,
            returned = rows.Count,
            rows
        });
    }

    private async Task<List<MetricRow>> LoadMetricsAsync(long importId, CancellationToken ct)
    {
        return await _db.StaffingMetrics
            .AsNoTracking()
            .Where(x => x.ImportId == importId && !x.Division.IsTotalLevel)
            .Select(x => new MetricRow(
                x.Id,
                x.DivisionId,
                x.Division.NameOriginal,
                x.MetricKey,
                x.MetricValue,
                x.MetricDate))
            .ToListAsync(ct);
    }

    private static List<DivisionAnalyticsRow> BuildDivisionRows(List<MetricRow> metrics)
    {
        return metrics
            .GroupBy(x => new { x.DivisionId, x.DivisionName })
            .Select(g =>
            {
                var source = g.ToList();

                var headcountMetric = PickLatestMetric(source, HeadcountKeys);
                var needMetric = PickLatestMetric(source, NeedKeys);
                var staffingPctMetric = PickLatestMetric(source, StaffingPctKeys);
                var deficitMetric = PickLatestMetric(source, DeficitKeys);

                var headcount = headcountMetric?.MetricValue;
                var need = needMetric?.MetricValue;

                var staffingPct = staffingPctMetric?.MetricValue;

                // В БД проценты хранятся как 0.57, а на UI удобнее видеть 57
                if (staffingPct is not null && staffingPct is >= -2m and <= 2m)
                    staffingPct *= 100m;

                if (staffingPct is null && need.GetValueOrDefault() > 0m)
                    staffingPct = Math.Round(headcount.GetValueOrDefault() / need!.Value * 100m, 2);

                if (staffingPct is not null)
                    staffingPct = Math.Round(staffingPct.Value, 2);

                var deficit = deficitMetric?.MetricValue
                    ?? Math.Max(0m, need.GetValueOrDefault() - headcount.GetValueOrDefault());

                if (deficit < 0m)
                    deficit = 0m;

                var latestMetricDate = source
                    .OrderByDescending(x => x.MetricDate)
                    .ThenByDescending(x => x.Id)
                    .First()
                    .MetricDate;

                return new DivisionAnalyticsRow(
                    g.Key.DivisionId,
                    g.Key.DivisionName,
                    headcount,
                    headcountMetric?.MetricKey,
                    need,
                    needMetric?.MetricKey,
                    Math.Round(deficit, 2),
                    staffingPct,
                    staffingPctMetric?.MetricKey,
                    latestMetricDate);
            })
            .ToList();
    }

    private static MetricRow? PickLatestMetric(List<MetricRow> metrics, IEnumerable<string> preferredKeys)
    {
        foreach (var key in preferredKeys)
        {
            var match = metrics
                .Where(x => x.MetricKey.Equals(key, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.MetricDate)
                .ThenByDescending(x => x.Id)
                .FirstOrDefault();

            if (match is not null)
                return match;
        }

        return null;
    }

    private sealed record MetricRow(
        long Id,
        long DivisionId,
        string DivisionName,
        string MetricKey,
        decimal MetricValue,
        DateOnly MetricDate);

    private sealed record DivisionAnalyticsRow(
        long DivisionId,
        string DivisionName,
        decimal? Headcount,
        string? HeadcountKey,
        decimal? Need,
        string? NeedKey,
        decimal Deficit,
        decimal? StaffingPct,
        string? StaffingPctKey,
        DateOnly LatestMetricDate);
}