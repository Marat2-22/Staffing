using Microsoft.EntityFrameworkCore;
using Staffing.Domain.Enums;
using Staffing.Infrastructure.Persistence;

namespace Staffing.Infrastructure.Forecasting;

public sealed class ForecastService
{
    private readonly StaffingDbContext _db;

    public ForecastService(StaffingDbContext db)
    {
        _db = db;
    }

    public sealed record ForecastPointDto(
        long DivisionId,
        long PositionId,
        string MetricKey,
        MetricUnit Unit,
        DateOnly ForecastDate,
        decimal ForecastValue
    );

    public sealed record ForecastMonthlyTotalDto(
        DateOnly ForecastDate,
        decimal StaffTotal,
        decimal HeadcountTotal,
        decimal HireTotal,
        decimal OutflowTotal,
        decimal ReplenishmentTotal,
        decimal StaffingPct
    );

    public sealed record ForecastRunResult(
        DateOnly BaseMonth,
        int HorizonMonths,
        int SeriesProcessed,
        int PointsGenerated,
        List<ForecastPointDto> Points,
        List<ForecastMonthlyTotalDto> MonthlyTotals,
        List<string> Warnings,
        List<string> Errors
    );

    public async Task<ForecastRunResult> RunAsync(
        long importId,
        int horizonMonths,
        string rolesPath,
        decimal hireFactor,
        decimal outflowFactor,
        decimal replenishmentFactor,
        CancellationToken ct)
    {
        var warnings = new List<string>();
        var errors = new List<string>();
        var points = new List<ForecastPointDto>();

        if (horizonMonths <= 0)
            horizonMonths = 1;

        hireFactor = NormalizeFactor(hireFactor);
        outflowFactor = NormalizeFactor(outflowFactor);
        replenishmentFactor = NormalizeFactor(replenishmentFactor);

        var import = await _db.ReportImports
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == importId, ct);

        if (import is null)
            throw new InvalidOperationException($"Import id={importId} not found");

        var baseMonth = new DateOnly(import.ReportDate.Year, import.ReportDate.Month, 1);
        var nextMonth = baseMonth.AddMonths(1);

        var cfg = ForecastRolesLoader.Load(rolesPath);
        var roles = cfg.Roles;

        var requiredKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in roles.Staff) requiredKeys.Add(k);
        foreach (var k in roles.Headcount) requiredKeys.Add(k);
        foreach (var k in roles.Hire) requiredKeys.Add(k);
        foreach (var k in roles.Outflow) requiredKeys.Add(k);
        foreach (var k in roles.Replenishment) requiredKeys.Add(k);

        var monthMetrics = await _db.StaffingMetrics
            .AsNoTracking()
            .Where(m =>
                m.ImportId == importId &&
                m.MetricDate >= baseMonth &&
                m.MetricDate < nextMonth &&
                requiredKeys.Contains(m.MetricKey))
            .Select(m => new MetricRow(
                m.DivisionId,
                m.PositionId,
                m.MetricKey,
                m.MetricValue,
                m.MetricUnit,
                m.MetricDate))
            .ToListAsync(ct);

        var groups = monthMetrics
            .GroupBy(x => new { x.DivisionId, x.PositionId })
            .ToList();

        var seriesProcessed = 0;

        foreach (var g in groups)
        {
            var valuesByKey = g
                .GroupBy(x => x.MetricKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    gg => gg.Key,
                    gg => gg.OrderByDescending(r => r.MetricDate).First().MetricValue,
                    StringComparer.OrdinalIgnoreCase);

            var (headcountKey, L0) =
                ForecastMetricPicker.PickFirstKeyAndValue(valuesByKey, roles.Headcount);

            var (staffKey, S0) =
                ForecastMetricPicker.PickFirstKeyAndValue(valuesByKey, roles.Staff);

            if (L0 is null)
            {
                errors.Add($"DivisionId={g.Key.DivisionId} PositionId={g.Key.PositionId}: missing headcount (need one of: {string.Join(", ", roles.Headcount)})");
                continue;
            }

            if (S0 is null)
            {
                errors.Add($"DivisionId={g.Key.DivisionId} PositionId={g.Key.PositionId}: missing staff (need one of: {string.Join(", ", roles.Staff)})");
                continue;
            }

            var H0 = GetHireValue(
                valuesByKey,
                roles.Hire,
                warnings,
                $"DivisionId={g.Key.DivisionId} PositionId={g.Key.PositionId}");

            var (_, A0) = ForecastMetricPicker.PickFirstKeyAndValue(valuesByKey, roles.Outflow);
            if (A0 is null)
            {
                A0 = 0m;
                warnings.Add($"DivisionId={g.Key.DivisionId} PositionId={g.Key.PositionId}: missing outflow -> assumed 0");
            }

            var (_, R0) = ForecastMetricPicker.PickFirstKeyAndValue(valuesByKey, roles.Replenishment);
            if (R0 is null)
            {
                R0 = 0m;
                warnings.Add($"DivisionId={g.Key.DivisionId} PositionId={g.Key.PositionId}: missing replenishment -> assumed 0");
            }

            var S = S0.Value;
            var L = L0.Value;
            var H = H0;
            var A = A0.Value;
            var R = R0.Value;

            for (int step = 1; step <= horizonMonths; step++)
            {
                var forecastMonth = baseMonth.AddMonths(step);

                var S_next = Math.Round(S, 2);
                var H_next = RoundNonNegative(H * hireFactor);
                var A_next = RoundNonNegative(A * outflowFactor);
                var R_next = RoundNonNegative(R * replenishmentFactor);

                var L_next = L + H_next + R_next - A_next;
                if (L_next < 0m)
                    L_next = 0m;

                L_next = Math.Round(L_next, 2);

                if (!string.IsNullOrWhiteSpace(staffKey))
                {
                    points.Add(new ForecastPointDto(
                        g.Key.DivisionId,
                        g.Key.PositionId,
                        staffKey!,
                        MetricUnit.Count,
                        forecastMonth,
                        S_next));
                }

                if (!string.IsNullOrWhiteSpace(headcountKey))
                {
                    points.Add(new ForecastPointDto(
                        g.Key.DivisionId,
                        g.Key.PositionId,
                        headcountKey!,
                        MetricUnit.Count,
                        forecastMonth,
                        L_next));
                }

                var hireKeyToStore = roles.Hire.Count > 0 ? roles.Hire[0] : "hire";
                points.Add(new ForecastPointDto(
                    g.Key.DivisionId,
                    g.Key.PositionId,
                    hireKeyToStore,
                    MetricUnit.Count,
                    forecastMonth,
                    H_next));

                var outflowKeyToStore = roles.Outflow.Count > 0 ? roles.Outflow[0] : "outflow";
                points.Add(new ForecastPointDto(
                    g.Key.DivisionId,
                    g.Key.PositionId,
                    outflowKeyToStore,
                    MetricUnit.Count,
                    forecastMonth,
                    A_next));

                var replKeyToStore = roles.Replenishment.Count > 0 ? roles.Replenishment[0] : "replenishment";
                points.Add(new ForecastPointDto(
                    g.Key.DivisionId,
                    g.Key.PositionId,
                    replKeyToStore,
                    MetricUnit.Count,
                    forecastMonth,
                    R_next));

                L = L_next;
            }

            seriesProcessed++;
        }

        var monthlyTotals = BuildMonthlyTotals(
            points,
            roles.Staff,
            roles.Headcount,
            roles.Hire,
            roles.Outflow,
            roles.Replenishment);

        return new ForecastRunResult(
            BaseMonth: baseMonth,
            HorizonMonths: horizonMonths,
            SeriesProcessed: seriesProcessed,
            PointsGenerated: points.Count,
            Points: points,
            MonthlyTotals: monthlyTotals,
            Warnings: warnings,
            Errors: errors
        );
    }

    private static List<ForecastMonthlyTotalDto> BuildMonthlyTotals(
        List<ForecastPointDto> points,
        IEnumerable<string> staffKeys,
        IEnumerable<string> headcountKeys,
        IEnumerable<string> hireKeys,
        IEnumerable<string> outflowKeys,
        IEnumerable<string> replenishmentKeys)
    {
        var staffKeySet = new HashSet<string>(staffKeys, StringComparer.OrdinalIgnoreCase);
        var headcountKeySet = new HashSet<string>(headcountKeys, StringComparer.OrdinalIgnoreCase);
        var hireKeySet = new HashSet<string>(hireKeys, StringComparer.OrdinalIgnoreCase);
        var outflowKeySet = new HashSet<string>(outflowKeys, StringComparer.OrdinalIgnoreCase);
        var replKeySet = new HashSet<string>(replenishmentKeys, StringComparer.OrdinalIgnoreCase);

        return points
            .GroupBy(x => x.ForecastDate)
            .OrderBy(x => x.Key)
            .Select(g =>
            {
                var staffTotal = g
                    .Where(x => staffKeySet.Contains(x.MetricKey))
                    .Sum(x => x.ForecastValue);

                var headcountTotal = g
                    .Where(x => headcountKeySet.Contains(x.MetricKey))
                    .Sum(x => x.ForecastValue);

                var hireTotal = g
                    .Where(x => hireKeySet.Contains(x.MetricKey))
                    .Sum(x => x.ForecastValue);

                var outflowTotal = g
                    .Where(x => outflowKeySet.Contains(x.MetricKey))
                    .Sum(x => x.ForecastValue);

                var replenishmentTotal = g
                    .Where(x => replKeySet.Contains(x.MetricKey))
                    .Sum(x => x.ForecastValue);

                var staffingPct = staffTotal > 0m
                    ? Math.Round(headcountTotal / staffTotal * 100m, 2)
                    : 0m;

                return new ForecastMonthlyTotalDto(
                    g.Key,
                    StaffTotal: Math.Round(staffTotal, 2),
                    HeadcountTotal: Math.Round(headcountTotal, 2),
                    HireTotal: Math.Round(hireTotal, 2),
                    OutflowTotal: Math.Round(outflowTotal, 2),
                    ReplenishmentTotal: Math.Round(replenishmentTotal, 2),
                    StaffingPct: staffingPct
                );
            })
            .ToList();
    }

    private static decimal NormalizeFactor(decimal factor)
    {
        if (factor < 0m)
            return 0m;

        if (factor > 5m)
            return 5m;

        return factor;
    }

    private static decimal RoundNonNegative(decimal value)
    {
        if (value < 0m)
            return 0m;

        return Math.Round(value, 2);
    }

    private static decimal GetHireValue(
        IReadOnlyDictionary<string, decimal> valuesByKey,
        List<string> hireKeys,
        List<string> warnings,
        string ctx)
    {
        if (hireKeys.Count == 0)
            return 0m;

        var totalKey = hireKeys[0];
        if (valuesByKey.TryGetValue(totalKey, out var total))
            return total;

        var sum = ForecastMetricPicker.SumExisting(valuesByKey, hireKeys.Skip(1));
        if (sum == 0m)
            warnings.Add($"{ctx}: missing hire -> assumed 0");

        return sum;
    }

    private sealed record MetricRow(
        long DivisionId,
        long PositionId,
        string MetricKey,
        decimal MetricValue,
        MetricUnit MetricUnit,
        DateOnly MetricDate
    );
}