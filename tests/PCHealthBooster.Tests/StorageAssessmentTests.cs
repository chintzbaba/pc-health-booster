using PCHealthBooster.Models;
using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

public class StorageAssessmentTests
{
    private static NvmeHealthLog Nvme(byte used = 7, byte warning = 0, byte spare = 100) => new(warning, 310, spare, 10, used, 1, 2);
    private static SmartData Smart(bool? predict = false, params (int Id, long Raw)[] values) => new(values.ToDictionary(v => v.Id, v => v.Raw), predict);

    [Fact]
    public void Nvme_UsesWearReportedByDrive() => Assert.Equal(93, StorageAssessment.Combine(null, Nvme(), null).HealthPercent);

    [Fact]
    public void Nvme_WearBeyondRatedLife_IsZeroNotNegative() => Assert.Equal(0, StorageAssessment.Combine(null, Nvme(used: 130), null).HealthPercent);

    [Fact]
    public void Nvme_WarningOrLowSpare_MeansFailing()
    {
        Assert.True(StorageAssessment.Combine(null, Nvme(warning: 1), null).Failing);
        Assert.True(StorageAssessment.Combine(null, Nvme(spare: 5), null).Failing);
        Assert.False(StorageAssessment.Combine(null, Nvme(), null).Failing);
    }

    [Fact]
    public void Smart_SectorErrorsLowerHealth()
    {
        var verdict = StorageAssessment.Combine(null, null, Smart(false, (5, 5), (9, 1200), (194, 0x0041_0020_0026), (12, 40)));

        Assert.Equal((90, false, 38.0, 1200L, 40L), (verdict.HealthPercent, verdict.Failing, verdict.Temperature, verdict.PowerOnHours, verdict.PowerCycles));
    }

    [Fact]
    public void Smart_WornSsd_TakesTheWorseFigure()
    {
        var windows = new WindowsDiskData(MediaKind.Ssd, 11, 0, Wear: 60, Temperature: 30);
        Assert.Equal(40, StorageAssessment.Combine(windows, null, Smart(false, (5, 0))).HealthPercent);
    }

    [Fact]
    public void AllZeroCounters_AreUnknown_NotPerfectHealth()
    {
        var windows = new WindowsDiskData(MediaKind.Ssd, 11, 0, 0, 0, 0);
        Assert.Null(StorageAssessment.Combine(windows, null, null).HealthPercent);
    }

    [Fact]
    public void HardDisk_WearCounterIsIgnored()
    {
        var windows = new WindowsDiskData(MediaKind.Hdd, 11, 0, Wear: 60, Temperature: 30);
        Assert.Null(StorageAssessment.Combine(windows, null, null).HealthPercent);
    }

    [Fact]
    public void UnhealthyInWindows_MeansFailing() =>
        Assert.True(StorageAssessment.Combine(new WindowsDiskData(MediaKind.Hdd, 11, 2), null, null).Failing);

    [Theory]
    [InlineData(7, true)]   // USB
    [InlineData(12, true)]  // SD card
    [InlineData(10, false)] // SAS
    [InlineData(17, false)] // NVMe
    public void BusType_DecidesExternal(int bus, bool external) =>
        Assert.Equal(external, new WindowsDiskData(MediaKind.Unknown, bus, 0).IsExternal);
}
