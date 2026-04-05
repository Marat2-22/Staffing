using System.Text.Json;

namespace Staffing.Infrastructure.Forecasting;

public static class ForecastRolesLoader
{
    private static readonly string[] DefaultStaff =
    [
        "staff_list_with_temp",
        "staff_list_may_with_temp",
        "staffing_01052025_staff",
        "staff_list_total"
    ];

    private static readonly string[] DefaultHeadcount =
    [
        "headcount_list_with_io",
        "headcount_list"
    ];

    private static readonly string[] DefaultHire =
    [
        "hire_plan_sep30_total",
        "hire_plan_sep",
        "hire_plan_sep30_free_hire",
        "hire_plan_sep30_students_practice",
        "hire_plan_sep30_training_groups"
    ];

    private static readonly string[] DefaultOutflow =
    [
        "expected_outflow_sep30"
    ];

    private static readonly string[] DefaultReplenishment =
    [
        "expected_replenishment_sep30"
    ];

    public static ForecastRolesConfig Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Forecast roles config not found: {path}");

        var json = File.ReadAllText(path);

        ForecastRolesConfig? cfg;
        try
        {
            cfg = JsonSerializer.Deserialize<ForecastRolesConfig>(
                json,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"Failed to parse forecast_roles.json at path '{path}'. {ex.Message}. Raw json: {Trim(json)}",
                ex);
        }

        if (cfg is null)
            throw new InvalidOperationException(
                $"Failed to deserialize forecast_roles.json at path '{path}'. Raw json: {Trim(json)}");

        cfg.Roles ??= new ForecastRolesConfig.RolesSection();

        FillIfEmpty(cfg.Roles.Staff, DefaultStaff);
        FillIfEmpty(cfg.Roles.Headcount, DefaultHeadcount);
        FillIfEmpty(cfg.Roles.Hire, DefaultHire);
        FillIfEmpty(cfg.Roles.Outflow, DefaultOutflow);
        FillIfEmpty(cfg.Roles.Replenishment, DefaultReplenishment);

        if (cfg.Roles.Headcount.Count == 0)
            throw new InvalidOperationException(
                $"forecast_roles.json at path '{path}': roles.headcount is empty. Raw json: {Trim(json)}");

        if (cfg.Roles.Staff.Count == 0)
            throw new InvalidOperationException(
                $"forecast_roles.json at path '{path}': roles.staff is empty. Raw json: {Trim(json)}");

        return cfg;
    }

    private static void FillIfEmpty(List<string> target, IEnumerable<string> defaults)
    {
        if (target.Count > 0)
            return;

        foreach (var item in defaults.Distinct(StringComparer.OrdinalIgnoreCase))
            target.Add(item);
    }

    private static string Trim(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "<empty>";

        var compact = text
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Trim();

        return compact.Length <= 500
            ? compact
            : compact[..500] + "...";
    }
}