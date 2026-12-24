namespace PCHealthBooster.Services;

/// <summary>
/// Pure functions for interpreting SATA/ATA S.M.A.R.T. data returned by
/// MSStorageDriver_FailurePredictData. No I/O, so it is fully unit-testable.
/// </summary>
internal static class SmartParser
{
    private const int RecordSize = 12;
    private const int HeaderSize = 2; // revision number

    /// <summary>
    /// Parses the 362-byte VendorSpecific table into {attribute ID -> 6-byte little-endian raw value}.
    /// Record layout: id(1) flags(2) current(1) worst(1) raw(6) reserved(1).
    /// </summary>
    public static Dictionary<int, long> ParseAttributes(byte[]? vendorSpecific)
    {
        var result = new Dictionary<int, long>();
        if (vendorSpecific is null) return result;

        for (var i = HeaderSize; i + RecordSize <= vendorSpecific.Length; i += RecordSize)
        {
            var id = vendorSpecific[i];
            if (id == 0) continue; // unused slot

            long raw = 0;
            for (var b = 0; b < 6; b++)
                raw |= (long)vendorSpecific[i + 5 + b] << (8 * b);

            result[id] = raw;
        }

        return result;
    }

    /// <summary>
    /// Coarse green/amber/red heuristic: start at 100 and dock points for reallocated,
    /// pending and uncorrectable sectors. A drive-reported failure prediction forces 10.
    /// </summary>
    public static int EstimateHealth(long reallocated, long pending, long uncorrectable, bool? predictFailure)
    {
        if (predictFailure == true) return 10;

        var health = 100;
        health -= (int)(Math.Min(reallocated, 20) * 2);   // up to -40
        health -= (int)(Math.Min(pending, 10) * 3);       // up to -30
        health -= (int)(Math.Min(uncorrectable, 10) * 3); // up to -30
        return Math.Clamp(health, 0, 100);
    }

    /// <summary>
    /// Attribute 194 stores the current temperature in the low byte; many drives put
    /// min/max in the upper raw bytes, so only the low byte is meaningful.
    /// </summary>
    public static int? ExtractTemperature(long rawValue)
    {
        var t = (int)(rawValue & 0xFF);
        return t is > 0 and < 128 ? t : null;
    }
}
