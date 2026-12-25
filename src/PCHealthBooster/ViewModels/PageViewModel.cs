using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PCHealthBooster.Services;

namespace PCHealthBooster.ViewModels;

/// <summary>Shared busy/status handling. Every operation reports failure in the page instead of crashing.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "";

    public bool IsIdle => !IsBusy;

    public abstract IAsyncRelayCommand LoadCommand { get; }

    private static int _changes;
    private int? _loadedAt;

    /// <summary>True for pages whose figures depend on what other pages do.</summary>
    protected virtual bool ReloadsAfterChanges => false;

    /// <summary>Call after cleaning files or changing startup apps, so the Overview doesn't show old figures.</summary>
    protected static void MarkChanged() => _changes++;

    public void LoadIfNeeded()
    {
        if (IsBusy || (_loadedAt is { } at && (!ReloadsAfterChanges || at == _changes))) return;
        _loadedAt = _changes;
        LoadCommand.Execute(null);
    }

    protected async Task RunAsync(string working, Func<Task<string>> work)
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusMessage = working;
        try { StatusMessage = await work(); }
        catch (OperationCanceledException) { StatusMessage = "Canceled."; }
        catch (Exception ex)
        {
            Log.Error($"{GetType().Name}: {working}", ex);
            StatusMessage = $"That didn't work: {ex.Message}";
        }
        finally { IsBusy = false; }
    }
}
