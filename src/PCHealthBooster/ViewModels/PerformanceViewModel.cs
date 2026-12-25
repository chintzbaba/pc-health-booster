using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PCHealthBooster.Models;
using PCHealthBooster.Services;

namespace PCHealthBooster.ViewModels;

public sealed partial class PerformanceViewModel(IPowerService power, IPageFileService pageFile, IDialogs dialogs) : PageViewModel
{
    private bool _loading;
    private PageFileState? _pageFileState;

    [ObservableProperty] private IReadOnlyList<PowerPlan> _plans = [];
    [ObservableProperty] private PowerPlan? _selectedPlan;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEfficiency), nameof(IsBalanced), nameof(IsPerformance), nameof(SupportsModes))]
    private PowerMode? _mode;

    [ObservableProperty] private bool _isAutomatic = true;
    [ObservableProperty] private double? _initialMb;
    [ObservableProperty] private double? _maximumMb;
    [ObservableProperty] private string _pageFileSummary = "";
    [ObservableProperty] private bool _restartNeeded;

    public bool SupportsModes => Mode is not null;
    public bool IsEfficiency { get => Mode == PowerMode.Efficiency; set => ChooseMode(value, PowerMode.Efficiency); }
    public bool IsBalanced { get => Mode == PowerMode.Balanced; set => ChooseMode(value, PowerMode.Balanced); }
    public bool IsPerformance { get => Mode == PowerMode.Performance; set => ChooseMode(value, PowerMode.Performance); }

    public override IAsyncRelayCommand LoadCommand => RefreshCommand;

    [RelayCommand]
    private Task RefreshAsync() => RunAsync("Reading settings", async () =>
    {
        ShowPower(await Task.Run(power.Read));
        ShowPageFile(await Task.Run(pageFile.Read));
        return "";
    });

    private void ShowPower(PowerState state)
    {
        _loading = true;
        if (!Plans.SequenceEqual(state.Plans)) Plans = state.Plans;
        SelectedPlan = Plans.FirstOrDefault(p => p.Id == state.ActivePlan);
        Mode = state.Mode;
        // Also when the mode is unchanged: after a refused change the buttons must go back.
        OnPropertyChanged(nameof(IsEfficiency));
        OnPropertyChanged(nameof(IsBalanced));
        OnPropertyChanged(nameof(IsPerformance));
        _loading = false;
    }

    private void ShowPageFile(PageFileState state)
    {
        _pageFileState = state;
        IsAutomatic = state.InitialMb is null;
        InitialMb = state.InitialMb ?? 4096;
        MaximumMb = state.MaximumMb ?? Math.Max(8192, state.TotalRamMb);
        PageFileSummary = $"In use now: {ByteSize.Format((long)state.InUseMb << 20)} of {ByteSize.Format((long)state.AllocatedMb << 20)}. "
            + $"This PC has {ByteSize.Format((long)state.TotalRamMb << 20)} of memory.";
    }

    partial void OnSelectedPlanChanged(PowerPlan? value)
    {
        if (_loading || value is null) return;
        Change($"Power plan set to {value.Name}.", () => power.SetPlan(value.Id));
    }

    private void ChooseMode(bool selected, PowerMode mode)
    {
        if (_loading || !selected || Mode == mode) return;
        Change("Power mode changed.", () => power.SetMode(mode));
    }

    private void Change(string success, Action change)
    {
        string? error = null;
        try { change(); }
        catch (Exception ex)
        {
            Log.Error("Changing power settings", ex);
            error = $"Couldn't change the setting: {ex.Message}";
        }
        // Show what Windows actually applied, not what was asked for.
        try { ShowPower(power.Read()); }
        catch (Exception ex) { Log.Error("Reading power settings", ex); }
        StatusMessage = error ?? success;
    }

    [RelayCommand]
    private async Task ApplyPageFileAsync()
    {
        if (_pageFileState is not { } state) return;
        var automatic = IsAutomatic;
        int initial = (int)(InitialMb ?? 0), maximum = (int)(MaximumMb ?? 0);
        if (!automatic && PageFileService.Validate(initial, maximum, state) is { } problem)
        {
            StatusMessage = problem;
            return;
        }

        var question = automatic
            ? "Windows will manage the size. This is the best choice for most PCs."
            : $"Virtual memory will be set to {initial:N0}\u2013{maximum:N0} MB. You can switch back to automatic at any time.";
        if (!await dialogs.ConfirmAsync("Change virtual memory?", question, "Change")) return;

        await RunAsync("Saving", async () =>
        {
            ShowPageFile(await Task.Run(() =>
            {
                if (automatic) pageFile.SetAutomatic(); else pageFile.SetCustom(initial, maximum);
                return pageFile.Read();
            }));
            RestartNeeded = true;
            return "Saved. Restart your PC for this to take effect.";
        });
    }
}
