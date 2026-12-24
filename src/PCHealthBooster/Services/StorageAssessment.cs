using PCHealthBooster.Models;

namespace PCHealthBooster.Services;

/// <summary>Windows' own per-disk telemetry (MSFT_PhysicalDisk + MSFT_StorageReliabilityCounter).</summary>
internal sealed record WindowsDiskData(MediaKind Media, int BusType, int HealthStatus,
    int? Wear = null, int? Temperature = null, long? PowerOnHours = null)
{
    public bool IsNvme => BusType == 17;
    public bool IsExternal => BusType is 4 or 7 or 12 or 13; // 1394, USB, SD, MMC
    // Drives without counters report all zeros, which must not be read as "0% worn".
    public bool HasCounters => Wear > 0 || Temperature > 0 || PowerOnHours > 0;
}

internal sealed record SmartData(IReadOnlyDictionary<int, long> Attributes, bool? PredictFailure);

internal sealed record StorageVerdict(int? HealthPercent, bool Failing, double? Temperature, long? PowerOnHours,
    long? PowerCycles, string Source);

/// <summary>Combines whatever telemetry a drive offers into one verdict. Pure, so it is unit-tested.</summary>
internal static class StorageAssessment
{
    public static StorageVerdict Combine(WindowsDiskData? windows, NvmeHealthLog? nvme, SmartData? smart)
    {
        var windowsFailing = windows?.HealthStatus == 2;

        if (nvme is not null)
        {
            var failing = windowsFailing || nvme.CriticalWarning != 0 || nvme.AvailableSpare < nvme.SpareThreshold;
            return new StorageVerdict(Math.Clamp(100 - nvme.PercentageUsed, 0, 100), failing,
                nvme.TemperatureCelsius, nvme.PowerOnHours, nvme.PowerCycles, "Wear level reported by the drive");
        }

        var counters = windows is { HasCounters: true } ? windows : null;
        int? wearHealth = windows?.Media is MediaKind.Ssd or MediaKind.NvmeSsd && counters?.Wear is { } wear
            ? Math.Clamp(100 - wear, 0, 100)
            : null;

        if (smart is { Attributes.Count: > 0 })
        {
            long Raw(int id) => smart.Attributes.TryGetValue(id, out var v) ? v & 0xFFFFFFFF : 0;
            var sectors = SmartParser.EstimateHealth(Raw(5), Raw(197), Raw(198), smart.PredictFailure);
            var temperature = smart.Attributes.TryGetValue(194, out var t) ? SmartParser.ExtractTemperature(t) : null;
            return new StorageVerdict(Math.Min(sectors, wearHealth ?? 100), windowsFailing || smart.PredictFailure == true,
                temperature ?? Positive(counters?.Temperature), smart.Attributes.ContainsKey(9) ? Raw(9) : counters?.PowerOnHours,
                smart.Attributes.ContainsKey(12) ? Raw(12) : null, "Estimated from S.M.A.R.T. sector errors");
        }

        var source = wearHealth is not null ? "Wear level reported by Windows"
            : windows?.HealthStatus is 0 or 1 or 2 ? "Windows status only; this drive does not share detailed health data"
            : "This drive does not share health data";
        return new StorageVerdict(wearHealth, windowsFailing || smart?.PredictFailure == true,
            Positive(counters?.Temperature), counters?.PowerOnHours, null, source);
    }

    private static double? Positive(int? value) => value > 0 ? value : null;
}
