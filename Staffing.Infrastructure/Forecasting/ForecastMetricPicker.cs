namespace Staffing.Infrastructure.Forecasting;

public static class ForecastMetricPicker
{
    public static (string? key, decimal? value) PickFirstKeyAndValue(
        IReadOnlyDictionary<string, decimal> valuesByMetricKey,
        IEnumerable<string> priorityKeys)
    {
        foreach (var k in priorityKeys)
            if (valuesByMetricKey.TryGetValue(k, out var v))
                return (k, v);

        return (null, null);
    }

    public static decimal SumExisting(
        IReadOnlyDictionary<string, decimal> valuesByMetricKey,
        IEnumerable<string> keys)
    {
        decimal sum = 0m;
        var any = false;

        foreach (var k in keys)
        {
            if (valuesByMetricKey.TryGetValue(k, out var v))
            {
                sum += v;
                any = true;
            }
        }

        return any ? sum : 0m;
    }
}