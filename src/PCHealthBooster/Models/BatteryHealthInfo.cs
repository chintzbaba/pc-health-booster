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

    public string HealthDisplay => HealthPercent is { } p ? $"{p}%" : "\u2013";

    public string Summary
    {
        get
        {
            var parts = new List<string> { $"{Status}, {CurrentChargePercent ?? 0}% charged" };
            if (FullChargeCapacityMwh is { } full && DesignCapacityMwh is { } design)
                parts.Add($"holds {full / 1000.0:0.#} of its original {design / 1000.0:0.#} Wh");
            return string.Join("  ·  ", parts);
        }
    }
}
