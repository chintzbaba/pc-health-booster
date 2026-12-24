using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

public class SmartParserTests
{
    /// <summary>Builds a 362-byte VendorSpecific table: 2-byte header + 30 x 12-byte records.</summary>
    private static byte[] BuildTable(params (byte Id, long Raw)[] attributes)
    {
        var buffer = new byte[362];
        var offset = 2;
        foreach (var (id, raw) in attributes)
        {
            buffer[offset] = id;
            for (var b = 0; b < 6; b++)
                buffer[offset + 5 + b] = (byte)((raw >> (8 * b)) & 0xFF);
            offset += 12;
        }
        return buffer;
    }

    [Fact]
    public void ParseAttributes_ReadsIdsAndRawValues()
    {
        var table = BuildTable((5, 3), (9, 12345), (194, 38), (197, 0));

        var attrs = SmartParser.ParseAttributes(table);

        Assert.Equal(3, attrs[5]);
        Assert.Equal(12345, attrs[9]);
        Assert.Equal(38, attrs[194]);
        Assert.Equal(0, attrs[197]);
        Assert.Equal(4, attrs.Count);
    }

    [Fact]
    public void ParseAttributes_ReadsFullSixByteRawValue()
    {
        var attrs = SmartParser.ParseAttributes(BuildTable((9, 0x0000_1234_5678_9ABC)));

        Assert.Equal(0x0000_1234_5678_9ABC, attrs[9]);
    }

    [Fact]
    public void ParseAttributes_SkipsUnusedSlots()
    {
        var attrs = SmartParser.ParseAttributes(new byte[362]);

        Assert.Empty(attrs);
    }

    [Fact]
    public void ParseAttributes_NullOrTinyBuffer_ReturnsEmpty()
    {
        Assert.Empty(SmartParser.ParseAttributes(null));
        Assert.Empty(SmartParser.ParseAttributes(Array.Empty<byte>()));
        Assert.Empty(SmartParser.ParseAttributes(new byte[8]));
    }

    [Theory]
    [InlineData(0, 0, 0, false, 100)]
    [InlineData(0, 0, 0, null, 100)]
    [InlineData(5, 0, 0, false, 90)]      // 5 reallocated  -> -10
    [InlineData(0, 2, 0, false, 94)]      // 2 pending      -> -6
    [InlineData(0, 0, 3, false, 91)]      // 3 uncorrectable-> -9
    [InlineData(1000, 0, 0, false, 60)]   // reallocated penalty capped at -40
    [InlineData(0, 1000, 0, false, 70)]   // pending penalty capped at -30
    [InlineData(0, 0, 1000, false, 70)]   // uncorrectable penalty capped at -30
    [InlineData(1000, 1000, 1000, false, 0)] // everything capped -> floor at 0
    [InlineData(0, 0, 0, true, 10)]       // drive predicts failure -> 10 regardless
    [InlineData(1000, 1000, 1000, true, 10)]
    public void EstimateHealth_AppliesPenaltiesAndCaps(
        long reallocated, long pending, long uncorrectable, bool? predictFailure, int expected)
    {
        Assert.Equal(expected, SmartParser.EstimateHealth(reallocated, pending, uncorrectable, predictFailure));
    }

    [Fact]
    public void EstimateHealth_HugeCountsDoNotOverflow()
    {
        Assert.Equal(0, SmartParser.EstimateHealth(long.MaxValue, long.MaxValue, long.MaxValue, false));
    }

    [Theory]
    [InlineData(38L, 38)]
    [InlineData(0x0041_0020_0026L, 38)]  // min/max packed into upper raw bytes: only low byte counts
    [InlineData(0L, null)]
    [InlineData(200L, null)]             // implausible
    public void ExtractTemperature_UsesLowByteOnly(long raw, int? expected)
    {
        Assert.Equal(expected, SmartParser.ExtractTemperature(raw));
    }
}
