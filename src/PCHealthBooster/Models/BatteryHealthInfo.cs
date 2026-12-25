namespace PCHealthBooster.Models;

/// <summary>Battery health snapshot. Desktops report IsPresent = false.</summary>
public sealed class BatteryHealthInfo
{
    public bool IsPresent { get; init; }
    public int? DesignCapacityMwh { get; init; }
    public int? FullChargeCapacityMwh { get; init; }

    /// <summary>0-100. (FullChargeCapacity / DesignCapacity) * 100, clamped.</summary>
    public int? HealthPercent { get; init; }
    public int? CurrentChargePercent { get; init; }
    public string Status { get; init; } = "Unknown";

    public string HealthLabel => HealthPercent switch
    {
        null => "Unknown",
        >= 85 => "Excellent",
        >= 65 => "Good",
        >= 45 => "Fair",
        _ => "Consider replacement"
    };

    public string HealthDisplay => HealthPercent is { } p ? $"{p}%" : "Unknown";
    public string HealthCaption => HealthPercent is null ? "" : HealthLabel;

    /// <summary>Good, Attention or Critical; picks the colour of the health bar.</summary>
    public string Level => HealthPercent < 45 ? "Critical" : HealthPercent < 65 ? "Attention" : "Good";

    public string Summary
    {
        get
        {
            var parts = new List<string> { $"{Status}, {CurrentChargePercent ?? 0}% charged" };
            if (FullChargeCapacityMwh is { } full && DesignCapacityMwh is { } design)
                parts.Add($"Holds {full / 1000.0:0.#} of its original {design / 1000.0:0.#} Wh");
            return string.Join(". ", parts) + ".";
        }
    }
}
