using System.Text.Json.Serialization;

namespace Staffing.Infrastructure.Forecasting;

public sealed class ForecastRolesConfig
{
    [JsonPropertyName("roles")]
    public RolesSection Roles { get; set; } = new();

    public sealed class RolesSection
    {
        [JsonPropertyName("staff")]
        public List<string> Staff { get; set; } = new();

        [JsonPropertyName("headcount")]
        public List<string> Headcount { get; set; } = new();

        [JsonPropertyName("hire")]
        public List<string> Hire { get; set; } = new();

        [JsonPropertyName("outflow")]
        public List<string> Outflow { get; set; } = new();

        [JsonPropertyName("replenishment")]
        public List<string> Replenishment { get; set; } = new();
    }
}