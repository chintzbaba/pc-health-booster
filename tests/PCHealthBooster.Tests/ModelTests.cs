using PCHealthBooster.Models;

namespace PCHealthBooster.Tests;

public class ModelTests
{
    private static StorageHealthInfo Drive(int? health) => new()
    {
        DeviceId = @"\\.\PHYSICALDRIVE0",
        Model = "Test drive",
        HealthPercent = health
    };

    [Theory]
    [InlineData(100, "Excellent")]
    [InlineData(90, "Excellent")]
    [InlineData(89, "Good")]
    [InlineData(70, "Good")]
    [InlineData(69, "Fair")]
    [InlineData(50, "Fair")]
    [InlineData(49, "Poor")]
    [InlineData(0, "Poor")]
    [InlineData(null, "Unknown")]
    public void StorageHealthLabel_MatchesBands(int? percent, string expected)
        => Assert.Equal(expected, Drive(percent).HealthLabel);

    [Theory]
    [InlineData(100, "Excellent")]
    [InlineData(85, "Excellent")]
    [InlineData(84, "Good")]
    [InlineData(65, "Good")]
    [InlineData(64, "Fair")]
    [InlineData(45, "Fair")]
    [InlineData(44, "Consider replacement")]
    [InlineData(null, "Unknown")]
    public void BatteryHealthLabel_MatchesBands(int? percent, string expected)
        => Assert.Equal(expected, new BatteryHealthInfo { IsPresent = true, HealthPercent = percent }.HealthLabel);

    [Fact]
    public void FailingDrive_IsNeverLabelledHealthy() => Assert.Equal("Failing",
        new StorageHealthInfo { DeviceId = "0", Model = "x", HealthPercent = 99, IsFailurePredicted = true }.HealthLabel);

    [Theory]
    [InlineData(0L, "0 bytes")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(512L << 30, "512 GB")]
    [InlineData(-5L, "0 bytes")]
    public void ByteSize_Formats(long bytes, string expected) => Assert.Equal(expected, ByteSize.Format(bytes));
}
