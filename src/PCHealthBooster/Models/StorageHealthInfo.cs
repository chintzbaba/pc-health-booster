namespace PCHealthBooster.Models;

public enum MediaKind { Unknown, Hdd, Ssd, NvmeSsd }

public enum ConnectionKind { Unknown, Internal, External }

/// <summary>Health snapshot for one physical disk (see Services/StorageHealthService.cs).</summary>
public sealed class StorageHealthInfo
{
    /// <summary>Windows device path, e.g. \\.\PHYSICALDRIVE0</summary>
    public required string DeviceId { get; init; }
    public required string Model { get; init; }
    public MediaKind MediaKind { get; init; } = MediaKind.Unknown;
    public ConnectionKind ConnectionKind { get; init; } = ConnectionKind.Unknown;
    public long SizeBytes { get; init; }

    /// <summary>0-100. Null when the device/driver doesn't expose enough data to estimate.</summary>
    public int? HealthPercent { get; init; }
    public double? TemperatureCelsius { get; init; }
    public long? PowerOnHours { get; init; }
    public long? PowerCycleCount { get; init; }
    public bool IsFailurePredicted { get; init; }

    /// <summary>Which data source populated this record, plus any caveats.</summary>
    public string DataSourceNote { get; init; } = string.Empty;

    /// <summary>Windows' own basic verdict, used when the drive shares no percentage.</summary>
    public bool WindowsReportsHealthy { get; init; }

    public string HealthDisplay => HealthPercent is { } p ? $"{p}%" : HealthLabel;

    /// <summary>Second line under the figure; empty when the figure is already the label.</summary>
    public string HealthCaption => HealthPercent is null ? "" : HealthLabel;

    public string HealthLabel => (IsFailurePredicted, HealthPercent) switch
    {
        (true, _) => "Failing",
        (_, null) => WindowsReportsHealthy ? "OK" : "Unknown",
        (_, >= 90) => "Excellent",
        (_, >= 70) => "Good",
        (_, >= 50) => "Fair",
        _ => "Poor"
    };

    public string Summary
    {
        get
        {
            var kind = MediaKind switch { MediaKind.NvmeSsd => "NVMe SSD", MediaKind.Ssd => "SSD", MediaKind.Hdd => "Hard disk", _ => "Drive" };
            var parts = new List<string> { $"{ConnectionKind} {kind}", ByteSize.Format(SizeBytes) };
            if (TemperatureCelsius is { } t) parts.Add($"{t:0} °C");
            if (PowerOnHours is { } h) parts.Add($"{h:N0} hours used");
            return string.Join("  ·  ", parts);
        }
    }
}
