using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PCHealthBooster.Services;

namespace PCHealthBooster.ViewModels;

public sealed partial class StartupItem(StartupEntry entry, Func<StartupItem, bool, bool> apply, Action changed) : ObservableObject
{
    private bool _isEnabled = entry.IsEnabled;

    public StartupEntry Entry { get; } = entry;
    public string DisplayName { get; } = entry.FriendlyName;
    public ImageSource? Icon { get; } = AppIcon.Load(entry.Executable);

    public string Detail { get; } = string.Join(", ", new[]
    {
        entry.TargetMissing ? "Program no longer installed" : entry.Publisher,
        entry.IsAllUsers ? "for all users" : "only for you"
    }.Where(s => s.Length > 0));

    /// <summary>Applies the change to Windows first; if that fails the switch goes back.</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value) return;
            if (apply(this, value))
            {
                _isEnabled = value;
                changed();
            }
            OnPropertyChanged();
        }
    }
}

public sealed partial class StartupViewModel(IStartupService service) : PageViewModel
{
    public ObservableCollection<StartupItem> Items { get; } = [];

    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _headline = "Startup apps";

    public override IAsyncRelayCommand LoadCommand => RefreshCommand;

    [RelayCommand]
    private Task RefreshAsync() => RunAsync("Reading startup apps", async () =>
    {
        var entries = await service.GetEntriesAsync();
        Items.Clear();
        foreach (var entry in entries) Items.Add(new StartupItem(entry, Apply, UpdateHeadline));
        IsEmpty = Items.Count == 0;
        UpdateHeadline();
        return "";
    });

    private bool Apply(StartupItem item, bool enabled)
    {
        try
        {
            service.SetEnabled(item.Entry, enabled);
            MarkChanged();
            StatusMessage = enabled ? $"{item.DisplayName} will start with Windows." : $"{item.DisplayName} won't start with Windows any more.";
            return true;
        }
        catch (Exception ex)
        {
            Log.Error($"Changing startup app {item.Entry.Name}", ex);
            StatusMessage = $"Couldn't change {item.DisplayName}: {ex.Message}";
            return false;
        }
    }

    private void UpdateHeadline() => Headline = $"{Items.Count(i => i.IsEnabled)} of {Items.Count} apps start with Windows";
}
