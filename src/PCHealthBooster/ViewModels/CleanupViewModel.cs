using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PCHealthBooster.Models;
using PCHealthBooster.Services;
using Wpf.Ui.Controls;

namespace PCHealthBooster.ViewModels;

public sealed partial class CleanupItem(CleanupCategory category) : ObservableObject
{
    public CleanupCategory Category { get; } = category;

    [ObservableProperty] private bool _isSelected = category.SelectedByDefault;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText), nameof(HasFiles))]
    private CleanupScan? _scan;

    public bool HasFiles => Scan?.Bytes > 0;

    public SymbolRegular Icon => Category.Id switch
    {
        "windows-temp" => SymbolRegular.Window24,
        "shader-cache" => SymbolRegular.Games24,
        "crash-reports" => SymbolRegular.Bug24,
        "windows-update" => SymbolRegular.ArrowDownload24,
        CleanupCategory.RecycleBinId => SymbolRegular.Delete24,
        var id when id.StartsWith("browser-", StringComparison.Ordinal) => SymbolRegular.Globe24,
        _ => SymbolRegular.Document24
    };

    public string SizeText => Scan switch
    {
        null => "",
        { Bytes: 0 } => "Nothing to clean",
        var s => ByteSize.Format(s.Bytes)
    };
}

public sealed partial class CleanupViewModel(ICleanupService service, IDialogs dialogs) : PageViewModel
{
    public ObservableCollection<CleanupItem> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand))]
    private long _selectedBytes;

    [ObservableProperty] private string _headline = "Checking for unneeded files";
    [ObservableProperty] private string _cleanButtonText = "Clean";

    public override IAsyncRelayCommand LoadCommand => ScanCommand;

    [RelayCommand]
    private Task ScanAsync() => RunAsync("Looking for files you can remove", async () =>
    {
        await RescanAsync();
        var total = Items.Sum(i => i.Scan?.Bytes ?? 0);
        Headline = total == 0 ? "Nothing to clean up" : $"{ByteSize.Format(total)} can be removed";
        return "Nothing is deleted until you confirm.";
    });

    private bool CanClean() => SelectedBytes > 0;

    [RelayCommand(CanExecute = nameof(CanClean))]
    private async Task CleanAsync()
    {
        var chosen = Items.Where(i => i.IsSelected && i.HasFiles).ToList();
        if (chosen.Count == 0) return;

        var list = string.Join(Environment.NewLine, chosen.Select(i => $"•  {i.Category.Name} ({i.SizeText})"));
        if (!await dialogs.ConfirmAsync("Permanently delete these files?",
                $"{list}{Environment.NewLine}{Environment.NewLine}This can't be undone. Files in use are left alone.", "Delete")) return;

        await RunAsync("Cleaning", async () =>
        {
            long freed = 0, skipped = 0;
            var notes = new List<string>();
            foreach (var item in chosen)
            {
                var result = await service.CleanAsync(item.Category);
                freed += result.BytesFreed;
                skipped += result.FilesSkipped;
                if (result.Note is not null) notes.Add(result.Note);
            }
            await RescanAsync();
            MarkChanged();
            Headline = $"Freed {ByteSize.Format(freed)}";
            if (skipped > 0) notes.Insert(0, skipped == 1 ? "1 file in use was left alone." : $"{skipped:N0} files in use were left alone.");
            return notes.Count == 0 ? "All done." : string.Join(" ", notes);
        });
    }

    private async Task RescanAsync()
    {
        if (Items.Count == 0)
            foreach (var category in service.GetCategories())
            {
                var item = new CleanupItem(category);
                item.PropertyChanged += (_, _) => UpdateSelection();
                Items.Add(item);
            }
        foreach (var item in Items) item.Scan = await service.ScanAsync(item.Category);
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        SelectedBytes = Items.Where(i => i.IsSelected).Sum(i => i.Scan?.Bytes ?? 0);
        CleanButtonText = SelectedBytes > 0 ? $"Clean {ByteSize.Format(SelectedBytes)}" : "Clean";
    }
}
