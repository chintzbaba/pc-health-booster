using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PCHealthBooster.Models;
using PCHealthBooster.Services;

namespace PCHealthBooster.ViewModels;

public sealed partial class DashboardViewModel(IStorageHealthService storage, IBatteryHealthService batteryService,
    ICleanupService cleanup, IStartupService startup, ISystemInfo system) : PageViewModel
{
    [ObservableProperty] private IReadOnlyList<StorageHealthInfo> _drives = [];
    [ObservableProperty] private BatteryHealthInfo? _battery;
    [ObservableProperty] private IReadOnlyList<HealthIssue> _issues = [];
    [ObservableProperty] private Severity? _overall;
    [ObservableProperty] private string _headline = "Checking your PC";
    [ObservableProperty] private string _subheadline = "This usually takes a few seconds.";
    [ObservableProperty] private string _junkText = "\u2013";
    [ObservableProperty] private string _startupText = "\u2013";
    [ObservableProperty] private DiskSpaceInfo? _systemDrive;
    [ObservableProperty] private MemoryInfo? _memory;

    public string DiskText => SystemDrive is { } d ? ByteSize.Format(d.FreeBytes) : "\u2013";
    public string MemoryText => Memory is { } m ? $"{m.UsedPercent}%" : "\u2013";
    partial void OnSystemDriveChanged(DiskSpaceInfo? value) => OnPropertyChanged(nameof(DiskText));
    partial void OnMemoryChanged(MemoryInfo? value) => OnPropertyChanged(nameof(MemoryText));

    public override IAsyncRelayCommand LoadCommand => RefreshCommand;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var finished = false;
        Overall = null;
        Headline = "Checking your PC";
        Subheadline = "This usually takes a few seconds.";

        await RunAsync("", async () =>
        {
            SystemDrive = system.GetSystemDrive();
            Memory = system.GetMemory();

            var drivesTask = storage.GetAllDrivesHealthAsync();
            var batteryTask = batteryService.GetBatteryHealthAsync();
            var startupTask = startup.GetEntriesAsync();
            var junkTask = Task.WhenAll(cleanup.GetCategories().Where(c => c.SelectedByDefault).Select(c => cleanup.ScanAsync(c)));

            Drives = await drivesTask;
            Battery = await batteryTask;
            var enabled = (await startupTask).Count(e => e.IsEnabled);
            StartupText = enabled.ToString();
            var junk = (await junkTask).Sum(s => s.Bytes);
            JunkText = ByteSize.Format(junk);

            Issues = HealthEvaluator.Evaluate(Drives, Battery, SystemDrive, Memory, junk, enabled);
            Overall = HealthEvaluator.Overall(Issues);
            Headline = Overall switch
            {
                Severity.Critical => "Your PC needs attention now",
                Severity.Attention => "A few things need your attention",
                _ => "Your PC is in good shape"
            };
            Subheadline = Issues.Count switch
            {
                0 => "No problems found.",
                1 => "1 recommendation below.",
                _ => $"{Issues.Count} recommendations below."
            };
            finished = true;
            return $"Last checked at {DateTime.Now:t}";
        });

        if (!finished)
        {
            Headline = "The check didn't finish";
            Subheadline = "Try again. Details are in the log file on the About page.";
        }
    }
}
