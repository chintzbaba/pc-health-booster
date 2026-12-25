using Microsoft.Win32;
using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

/// <summary>Runs the real services against this machine.</summary>
[Trait("Category", "Integration")]
public class IntegrationTests
{
    /// <summary>Set only in CI, where the machine is thrown away: allows tests that change system settings.</summary>
    private static bool MayChangeSystem => Environment.GetEnvironmentVariable("PCHB_SYSTEM_TESTS") == "1";

    [Fact]
    public async Task Storage_FindsDrives()
    {
        var drives = await new StorageHealthService().GetAllDrivesHealthAsync();
        Assert.NotEmpty(drives);
        Assert.All(drives, d => Assert.True(d.SizeBytes > 0 && d.Model.Length > 0 && d.HealthPercent is null or (>= 0 and <= 100)));
    }

    [Fact]
    public async Task Startup_DisableAndEnable_RoundTripsThroughWindows()
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        var name = $"pchb-test-{Guid.NewGuid():N}";
        var service = new StartupService();
        using var key = Registry.CurrentUser.CreateSubKey(run);
        key.SetValue(name, "\"C:\\Windows\\System32\\notepad.exe\" /x");
        try
        {
            async Task<StartupEntry> Read() => Assert.Single(await service.GetEntriesAsync(), e => e.Name == name);
            var entry = await Read();
            Assert.True(entry.IsEnabled);
            Assert.False(entry.TargetMissing);
            Assert.Contains("Microsoft", entry.Publisher);
            service.SetEnabled(entry, false);
            Assert.False((await Read()).IsEnabled);
            service.SetEnabled(entry, true);
            Assert.True((await Read()).IsEnabled);
            Assert.NotNull(key.GetValue(name)); // the original entry is never deleted
        }
        finally
        {
            key.DeleteValue(name, false);
            using var state = Registry.CurrentUser.OpenSubKey(approved, true);
            state?.DeleteValue(name, false);
        }
    }

    [Fact]
    public void Power_PlanSwitch_IsAppliedAndRestored()
    {
        var service = new PowerService();
        var before = service.Read();
        Assert.NotEmpty(before.Plans);
        Assert.Contains(before.Plans, p => p.Id == before.ActivePlan);
        if (!MayChangeSystem || before.Plans.Count < 2) return;

        var other = before.Plans.First(p => p.Id != before.ActivePlan);
        try
        {
            service.SetPlan(other.Id);
            Assert.Equal(other.Id, service.Read().ActivePlan);
        }
        finally { service.SetPlan(before.ActivePlan); }
        Assert.Equal(before.ActivePlan, service.Read().ActivePlan);
    }

    [Fact]
    public void Power_Mode_IsAppliedWhenSupported()
    {
        if (!MayChangeSystem) return;
        var service = new PowerService();
        var before = service.Read().ActivePlan;
        try
        {
            service.SetPlan(new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"));
            if (service.Read().Mode is null) return;
            foreach (var mode in new[] { PowerMode.Performance, PowerMode.Efficiency, PowerMode.Balanced })
            {
                service.SetMode(mode);
                Assert.Equal(mode, service.Read().Mode);
            }
        }
        finally { service.SetPlan(before); }
    }

    [Fact]
    public void PageFile_CustomAndAutomatic_AreWrittenToWindows()
    {
        var service = new PageFileService();
        Assert.True(service.Read().TotalRamMb > 0);
        if (!MayChangeSystem) return;

        const string path = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
        using var key = Registry.LocalMachine.OpenSubKey(path, true)!;
        var original = key.GetValue("PagingFiles")!;
        try
        {
            service.SetCustom(2048, 4096);
            var custom = service.Read();
            Assert.Equal((false, 2048, 4096), (custom.IsAutomatic, custom.InitialMb, custom.MaximumMb));
            service.SetAutomatic();
            Assert.True(service.Read().IsAutomatic);
            Assert.Throws<ArgumentException>(() => service.SetCustom(1, 1));
        }
        finally { key.SetValue("PagingFiles", original, RegistryValueKind.MultiString); }
    }

    [Fact]
    public async Task Cleanup_ScansEveryRealCategory()
    {
        var service = new CleanupService();
        foreach (var category in service.GetCategories())
            Assert.True((await service.ScanAsync(category)).Bytes >= 0);
    }
}
