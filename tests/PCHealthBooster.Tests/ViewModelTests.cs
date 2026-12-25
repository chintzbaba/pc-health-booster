using PCHealthBooster.Models;
using PCHealthBooster.Services;
using PCHealthBooster.ViewModels;

namespace PCHealthBooster.Tests;

public class ViewModelTests
{
    private sealed class FakeCleanup : ICleanupService
    {
        public List<string> Cleaned { get; } = [];
        public IReadOnlyList<CleanupCategory> GetCategories() => [new("a", "Junk", "", true, []), new("b", "Bin", "", false, [])];
        public Task<CleanupScan> ScanAsync(CleanupCategory c, CancellationToken ct = default) =>
            Task.FromResult(Cleaned.Contains(c.Id) ? new CleanupScan(0, 0) : new CleanupScan(2048, 2));
        public Task<CleanupResult> CleanAsync(CleanupCategory c, CancellationToken ct = default)
        {
            Cleaned.Add(c.Id);
            return Task.FromResult(new CleanupResult(2048, 2, 1));
        }
    }

    private sealed class FakeDialogs(bool answer) : IDialogs
    {
        public int Asked { get; private set; }
        public Task<bool> ConfirmAsync(string title, string message, string confirmText) { Asked++; return Task.FromResult(answer); }
    }

    private sealed class FakeStartup(bool fail = false) : IStartupService
    {
        public bool? Last { get; private set; }
        public Task<IReadOnlyList<StartupEntry>> GetEntriesAsync() =>
            Task.FromResult<IReadOnlyList<StartupEntry>>([new("App.lnk", "x", StartupSource.UserRun, true, "Contoso", false)]);
        public void SetEnabled(StartupEntry entry, bool enabled) { if (fail) throw new UnauthorizedAccessException("denied"); Last = enabled; }
    }

    private sealed class FakeStorage(Exception? error = null) : IStorageHealthService
    {
        public Task<IReadOnlyList<StorageHealthInfo>> GetAllDrivesHealthAsync(CancellationToken ct = default) => error is null
            ? Task.FromResult<IReadOnlyList<StorageHealthInfo>>([new() { DeviceId = "0", Model = "Disk", HealthPercent = 95 }])
            : Task.FromException<IReadOnlyList<StorageHealthInfo>>(error);
    }

    private sealed class FakeBattery : IBatteryHealthService
    {
        public Task<BatteryHealthInfo> GetBatteryHealthAsync(CancellationToken ct = default) => Task.FromResult(new BatteryHealthInfo());
    }

    private sealed class FakeSystem : ISystemInfo
    {
        public MemoryInfo GetMemory() => new(100, 60);
        public DiskSpaceInfo GetSystemDrive() => new("C:", 500L << 30, 300L << 30);
    }

    private sealed class FakePower : IPowerService
    {
        public PowerState State = new([new(Guid.Empty, "Balanced"), new(Guid.AllBitsSet, "High")], Guid.Empty, PowerMode.Balanced);
        public bool Refuse;
        public PowerState Read() => State;
        public void SetPlan(Guid id) => State = State with { ActivePlan = id, Mode = null };
        public void SetMode(PowerMode mode) { if (Refuse) throw new InvalidOperationException("no"); State = State with { Mode = mode }; }
    }

    private sealed class FakePageFile : IPageFileService
    {
        public string Written = "";
        public PageFileState Read() => new(true, null, null, 1000, 100, 8192, 100_000);
        public void SetAutomatic() => Written = "auto";
        public void SetCustom(int initialMb, int maximumMb) => Written = $"{initialMb}-{maximumMb}";
    }

    [Fact]
    public async Task Cleanup_DeletesOnlySelected_AfterConfirmation()
    {
        var service = new FakeCleanup();
        var vm = new CleanupViewModel(service, new FakeDialogs(true));
        await vm.ScanCommand.ExecuteAsync(null);
        Assert.Equal("Clean 2 KB", vm.CleanButtonText);

        await vm.CleanCommand.ExecuteAsync(null);

        Assert.Equal(["a"], service.Cleaned);
        Assert.Equal("Freed 2 KB", vm.Headline);
        Assert.Equal("1 file in use was left alone.", vm.StatusMessage);
        Assert.False(vm.CleanCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cleanup_Declined_DeletesNothing()
    {
        var service = new FakeCleanup();
        var dialogs = new FakeDialogs(false);
        var vm = new CleanupViewModel(service, dialogs);
        await vm.ScanCommand.ExecuteAsync(null);
        await vm.CleanCommand.ExecuteAsync(null);
        Assert.Equal(1, dialogs.Asked);
        Assert.Empty(service.Cleaned);
    }

    [Fact]
    public async Task Startup_ToggleApplies()
    {
        var service = new FakeStartup();
        var vm = new StartupViewModel(service);
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.Items[0].IsEnabled = false;
        Assert.Equal("App", vm.Items[0].DisplayName);
        Assert.False(service.Last);
        Assert.False(vm.Items[0].IsEnabled);
    }

    [Fact]
    public async Task Startup_FailedToggle_SwitchesBackAndExplains()
    {
        var vm = new StartupViewModel(new FakeStartup(fail: true));
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.Items[0].IsEnabled = false;
        Assert.True(vm.Items[0].IsEnabled);
        Assert.Contains("denied", vm.StatusMessage);
    }

    private static DashboardViewModel Dashboard(Exception? error = null) =>
        new(new FakeStorage(error), new FakeBattery(), new FakeCleanup(), new FakeStartup(), new FakeSystem());

    [Fact]
    public async Task Dashboard_SummarizesAHealthyPc()
    {
        var vm = Dashboard();
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal((Severity.Good, "Your PC is in good shape", "2 KB", "1 app", "40% of 100 bytes in use", false),
            (vm.Overall!.Value, vm.Headline, vm.JunkText, vm.StartupText, vm.MemoryText, vm.IsBusy));
    }

    [Fact]
    public async Task Dashboard_ReloadsOnlyAfterSomethingChanged()
    {
        var dashboard = Dashboard();
        var loads = 0;
        dashboard.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(dashboard.IsBusy) && dashboard.IsBusy) loads++; };
        dashboard.LoadIfNeeded();
        await (dashboard.RefreshCommand.ExecutionTask ?? Task.CompletedTask);
        dashboard.LoadIfNeeded();
        Assert.Equal(1, loads);

        var startup = new StartupViewModel(new FakeStartup());
        await startup.RefreshCommand.ExecuteAsync(null);
        startup.Items[0].IsEnabled = false;
        Assert.Equal("0 of 1 apps start with Windows", startup.Headline);
        dashboard.LoadIfNeeded();
        Assert.Equal(2, loads);
    }

    [Fact]
    public async Task Dashboard_FailedCheck_NeverClaimsGoodHealth()
    {
        var vm = Dashboard(new InvalidOperationException("boom"));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Null(vm.Overall);
        Assert.Equal("The check didn't finish", vm.Headline);
        Assert.Contains("boom", vm.StatusMessage);
    }

    [Fact]
    public async Task Performance_LoadingDoesNotChangeSettings_AndUserChoiceDoes()
    {
        var power = new FakePower();
        var vm = new PerformanceViewModel(power, new FakePageFile(), new FakeDialogs(true));
        var before = power.State;
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Same(before, power.State);

        vm.IsPerformance = true;
        Assert.Equal(PowerMode.Performance, power.State.Mode);
        vm.SelectedPlan = vm.Plans[1];
        Assert.Equal(Guid.AllBitsSet, power.State.ActivePlan);
        Assert.False(vm.SupportsModes);
    }

    [Fact]
    public async Task Performance_RefusedChange_ShowsRealState()
    {
        var vm = new PerformanceViewModel(new FakePower { Refuse = true }, new FakePageFile(), new FakeDialogs(true));
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.IsPerformance = true;
        Assert.True(vm.IsBalanced);
        Assert.StartsWith("Couldn't change", vm.StatusMessage);
    }

    [Fact]
    public async Task PageFile_InvalidSizesAreNeverWritten_ValidOnesAre()
    {
        var pageFile = new FakePageFile();
        var vm = new PerformanceViewModel(new FakePower(), pageFile, new FakeDialogs(true));
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.IsAutomatic = false;
        vm.InitialMb = null;
        await vm.ApplyPageFileCommand.ExecuteAsync(null);
        Assert.Equal("", pageFile.Written);
        Assert.False(vm.RestartNeeded);

        vm.InitialMb = 2048;
        vm.MaximumMb = 4096;
        await vm.ApplyPageFileCommand.ExecuteAsync(null);
        Assert.Equal("2048-4096", pageFile.Written);
        Assert.True(vm.RestartNeeded);
    }
}
