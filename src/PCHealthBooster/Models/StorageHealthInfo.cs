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

    /// <summary>Good, Attention or Critical; picks the colour of the health bar.</summary>
    public string Level => IsFailurePredicted || HealthPercent < 50 ? "Critical" : HealthPercent < 70 ? "Attention" : "Good";

    public string Kind
    {
        get
        {
            var kind = MediaKind switch { MediaKind.NvmeSsd => "NVMe SSD", MediaKind.Ssd => "SSD", MediaKind.Hdd => "hard disk", _ => "drive" };
            return $"{ConnectionKind} {kind}, {ByteSize.Format(SizeBytes)}";
        }
    }

    public string Usage => string.Join(", ", new[]
    {
        TemperatureCelsius is { } t ? $"{t:0} °C" : null,
        PowerOnHours is { } h ? $"{h:N0} hours used" : null
    }.OfType<string>());
}
