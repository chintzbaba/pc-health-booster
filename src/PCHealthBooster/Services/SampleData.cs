using PCHealthBooster.Models;

namespace PCHealthBooster.Services;

/// <summary>
/// Made-up readings for the UI test, so screens the test machine can't produce (warnings, a battery,
/// power modes) are checked too. Used only with --uitest; never touches Windows.
/// </summary>
internal sealed class SampleData : IStorageHealthService, IBatteryHealthService, ICleanupService, IStartupService,
    ISystemInfo, IPowerService, IPageFileService, IDialogs
{
    public IReadOnlyList<PowerPlan> Plans { get; } = [new(new("381b4222-f694-41f0-9685-ff5bb260df2e"), "Balanced"), new(Guid.AllBitsSet, "High performance")];
    public Guid Plan { get; private set; } = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public PowerMode Mode { get; private set; } = PowerMode.Balanced;
    public bool Refuse { get; set; }

    public Task<IReadOnlyList<StorageHealthInfo>> GetAllDrivesHealthAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<StorageHealthInfo>>(
    [
        new() { DeviceId = "0", Model = "Sample NVMe SSD 512GB", MediaKind = MediaKind.NvmeSsd, ConnectionKind = ConnectionKind.Internal, SizeBytes = 512L << 30, HealthPercent = 93, TemperatureCelsius = 41, PowerOnHours = 4210, DataSourceNote = "Wear level reported by the drive" },
        new() { DeviceId = "1", Model = "Sample USB Hard Drive 1TB", MediaKind = MediaKind.Hdd, ConnectionKind = ConnectionKind.External, SizeBytes = 1L << 40, HealthPercent = 30, IsFailurePredicted = true, DataSourceNote = "Estimated from S.M.A.R.T. sector errors" }
    ]);

    public Task<BatteryHealthInfo> GetBatteryHealthAsync(CancellationToken ct = default) => Task.FromResult(new BatteryHealthInfo
    {
        IsPresent = true, DesignCapacityMwh = 50000, FullChargeCapacityMwh = 41000, HealthPercent = 82, CurrentChargePercent = 64, Status = "Discharging"
    });

    public IReadOnlyList<CleanupCategory> GetCategories() => [new("sample", "Sample", "", true, [])];
    public Task<CleanupScan> ScanAsync(CleanupCategory category, CancellationToken ct = default) => Task.FromResult(new CleanupScan(3L << 30, 900));
    public Task<CleanupResult> CleanAsync(CleanupCategory category, CancellationToken ct = default) => Task.FromResult(new CleanupResult(0, 0, 0));
    public Task<IReadOnlyList<StartupEntry>> GetEntriesAsync() => Task.FromResult<IReadOnlyList<StartupEntry>>([]);
    public void SetEnabled(StartupEntry entry, bool enabled) { }
    public MemoryInfo GetMemory() => new(16L << 30, 6L << 30);
    public DiskSpaceInfo GetSystemDrive() => new("C:", 512L << 30, 200L << 30);

    PowerState IPowerService.Read() => new(Plans, Plan, Plan == Plans[0].Id ? Mode : null);
    public void SetPlan(Guid id) => Plan = id;
    public void SetMode(PowerMode mode)
    {
        if (Refuse) throw new InvalidOperationException("Refused by the test.");
        Mode = mode;
    }

    PageFileState IPageFileService.Read() => new(false, 4096, 8192, 4096, 512, 16384, 200_000);
    public void SetAutomatic() { }
    public void SetCustom(int initialMb, int maximumMb) { }
    public Task<bool> ConfirmAsync(string title, string message, string confirmText) => Task.FromResult(false);
}
