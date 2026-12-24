using PCHealthBooster.Models;
using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

public class HealthEvaluatorTests
{
    private const long Gb = 1L << 30;

    private static IReadOnlyList<HealthIssue> Evaluate(StorageHealthInfo? drive = null, BatteryHealthInfo? battery = null,
        long free = 200 * Gb, int memoryUsed = 50, long junk = 0, int startup = 3) =>
        HealthEvaluator.Evaluate(drive is null ? [] : [drive], battery ?? new(), new("C:", 500 * Gb, free),
            new(100, 100 - memoryUsed), junk, startup);

    private static StorageHealthInfo Drive(int? health = 95, bool failing = false, double? temperature = null, MediaKind kind = MediaKind.Hdd) =>
        new() { DeviceId = "0", Model = "Test", HealthPercent = health, IsFailurePredicted = failing, TemperatureCelsius = temperature, MediaKind = kind };

    [Fact]
    public void HealthyPc_HasNoIssues()
    {
        var issues = Evaluate(Drive());
        Assert.Empty(issues);
        Assert.Equal(Severity.Good, HealthEvaluator.Overall(issues));
    }

    [Fact]
    public void FailingDrive_IsCritical_EvenAtHighPercentage() =>
        Assert.Equal(Severity.Critical, HealthEvaluator.Overall(Evaluate(Drive(95, failing: true))));

    [Fact]
    public void UnknownHealth_IsNotAProblem() => Assert.Empty(Evaluate(Drive(null)));

    [Fact]
    public void SeriousIssuesComeFirst()
    {
        var issues = Evaluate(Drive(20), junk: 3 * Gb, startup: 12);
        Assert.Equal(Severity.Critical, issues[0].Severity);
        Assert.Equal(3, issues.Count);
    }

    [Theory]
    [InlineData(4, Severity.Critical)]
    [InlineData(40, Severity.Attention)]
    [InlineData(200, Severity.Good)]
    public void FreeSpace(long freeGb, Severity expected) => Assert.Equal(expected, HealthEvaluator.Overall(Evaluate(free: freeGb * Gb)));

    [Fact]
    public void Temperature_LimitDependsOnDriveType()
    {
        Assert.Single(Evaluate(Drive(temperature: 60, kind: MediaKind.Hdd)));
        Assert.Empty(Evaluate(Drive(temperature: 60, kind: MediaKind.NvmeSsd)));
    }

    [Fact]
    public void WornBattery_IsFlagged_ButMissingOneIsNot()
    {
        Assert.Single(Evaluate(battery: new() { IsPresent = true, HealthPercent = 40 }));
        Assert.Empty(Evaluate(battery: new() { IsPresent = false }));
    }
}
