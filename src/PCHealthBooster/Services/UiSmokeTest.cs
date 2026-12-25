using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PCHealthBooster.ViewModels;
using Wpf.Ui.Appearance;

namespace PCHealthBooster.Services;

/// <summary>
/// CI check: PCHealthBooster.exe --uitest folder. Opens every page in both themes, waits for it to load,
/// saves a picture, and fails on exceptions, broken bindings or pages that never finish loading.
/// </summary>
internal sealed class UiSmokeTest(string folder) : TraceListener
{
    private readonly List<string> _errors = [];

    public override void Write(string? message) { }
    public override void WriteLine(string? message) { if (message is not null) _errors.Add($"binding: {message}"); }

    public void Attach(MainWindow window)
    {
        Directory.CreateDirectory(folder);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        PresentationTraceSources.DataBindingSource.Listeners.Add(this);
        Application.Current.DispatcherUnhandledException += (_, e) => { _errors.Add(e.Exception.ToString()); e.Handled = true; };
        // Queued rather than hooked to Loaded, so it still runs and reports if the first page fails to open.
        window.Dispatcher.InvokeAsync(() => RunAsync(window), DispatcherPriority.ApplicationIdle);
    }

    private async Task RunAsync(MainWindow window)
    {
        try
        {
            foreach (var theme in new[] { ApplicationTheme.Dark, ApplicationTheme.Light })
            {
                ApplicationThemeManager.Apply(theme, Wpf.Ui.Controls.WindowBackdropType.None, false);
                foreach (var page in Enum.GetValues<AppPage>())
                {
                    try { window.GoTo(page); }
                    catch (Exception ex) { _errors.Add($"{page}: {ex}"); continue; }
                    await Task.Delay(1000);
                    var model = (window.CurrentPage as FrameworkElement)?.DataContext as PageViewModel;
                    if (window.CurrentPage is null) _errors.Add($"{page}: page did not open");
                    for (var i = 0; model is { IsBusy: true } && i < 90; i++) await Task.Delay(1000);
                    if (model is { IsBusy: true }) _errors.Add($"{page}: still loading after 90 seconds");
                    if (model?.StatusMessage.StartsWith("That didn't work", StringComparison.Ordinal) == true) _errors.Add($"{page}: {model.StatusMessage}");
                    await Task.Delay(500);
                    await CaptureAsync(window, $"{theme}-{page}");
                }
                if (theme == ApplicationTheme.Light) (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
                await CheckWarningsAsync(window, theme);
                await CheckPowerControlsAsync(window, theme);
                await CheckDialogAsync(window, theme);
            }
        }
        catch (Exception ex) { _errors.Add(ex.ToString()); }

        File.WriteAllLines(Path.Combine(folder, "errors.txt"), _errors);
        Application.Current.Shutdown(_errors.Count == 0 ? 0 : 1);
    }

    private static async Task<FrameworkElement> OpenWithSamplesAsync(MainWindow window, AppPage page, PageViewModel model)
    {
        window.GoTo(page);
        await Task.Delay(500);
        var view = (FrameworkElement)window.CurrentPage!;
        view.DataContext = model;
        await model.LoadCommand.ExecuteAsync(null);
        await Task.Delay(500);
        return view;
    }

    private async Task CheckWarningsAsync(MainWindow window, ApplicationTheme theme)
    {
        var samples = new SampleData();
        var view = await OpenWithSamplesAsync(window, AppPage.Dashboard, new DashboardViewModel(samples, samples, samples, samples, samples));
        await CaptureAsync(window, $"{theme}-Sample-Warnings");
        CheckAccent(theme, view);
        view.DataContext = new DashboardViewModel(new StorageHealthService(), new BatteryHealthService(), new CleanupService(), new StartupService(), new SystemInfo());
    }

    /// <summary>Main buttons must be readable: dark behind white text in light mode, light behind dark text in dark mode.</summary>
    private void CheckAccent(ApplicationTheme theme, FrameworkElement view)
    {
        var button = Find<Wpf.Ui.Controls.Button>(view).FirstOrDefault(b => b.Appearance == Wpf.Ui.Controls.ControlAppearance.Primary && b.IsVisible);
        if (button?.Background is not SolidColorBrush brush) { _errors.Add($"{theme}: no main button to check"); return; }
        var light = brush.Color.R * 0.3 + brush.Color.G * 0.59 + brush.Color.B * 0.11 > 128;
        if (light != (theme == ApplicationTheme.Dark)) _errors.Add($"{theme}: main button has the wrong colour {brush.Color}");
    }

    private async Task CheckPowerControlsAsync(MainWindow window, ApplicationTheme theme)
    {
        var samples = new SampleData();
        var model = new PerformanceViewModel(samples, samples, samples);
        var view = await OpenWithSamplesAsync(window, AppPage.Performance, model);
        await CaptureAsync(window, $"{theme}-Sample-Performance");

        var modes = Find<RadioButton>(view).ToList();
        if (modes.Count != 3) { _errors.Add($"Performance: expected 3 power modes, found {modes.Count}"); return; }
        modes[2].IsChecked = true;
        await Task.Delay(200);
        if (samples.Mode != PowerMode.Performance || modes[2].IsChecked != true) _errors.Add("Performance: choosing a power mode had no effect");
        samples.Refuse = true;
        modes[0].IsChecked = true;
        await Task.Delay(200);
        if (modes[0].IsChecked == true || modes[2].IsChecked != true) _errors.Add("Performance: a refused power mode still looks selected");
        samples.Refuse = false;
        var plans = Find<ComboBox>(view).Single();
        plans.SelectedIndex = 1;
        await Task.Delay(200);
        if (samples.Plan != samples.Plans[1].Id || plans.SelectedIndex != 1) _errors.Add("Performance: choosing a power plan had no effect");
        view.DataContext = new PerformanceViewModel(new PowerService(), new PageFileService(), new Dialogs());
    }

    private async Task CheckDialogAsync(MainWindow window, ApplicationTheme theme)
    {
        foreach (var accept in new[] { false, true })
        {
            _ = window.Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(1000);
                var box = Application.Current.Windows.OfType<Wpf.Ui.Controls.MessageBox>().FirstOrDefault();
                if (box is null) { _errors.Add("Dialog did not open"); return; }
                if (accept) await CaptureAsync(box, $"{theme}-Sample-Dialog");
                var text = accept ? "Delete" : "Cancel";
                var button = Find<System.Windows.Controls.Button>(box).FirstOrDefault(b => b.Content as string == text);
                if (button?.Command is null) { _errors.Add($"Dialog has no {text} button"); ((Window)box).Close(); return; }
                button.Command.Execute(button.CommandParameter);
            });
            var result = await new Dialogs().ConfirmAsync("Permanently delete these files?",
                "\u2022  Temporary files (328 MB)\n\u2022  Recycle Bin (1.2 GB)\n\nThis can't be undone. Files in use are left alone.", "Delete");
            if (result != accept) _errors.Add($"Dialog returned {result} for {(accept ? "Delete" : "Cancel")}");
        }
    }

    internal static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Find<T>(child)) yield return nested;
        }
    }

    private async Task CaptureAsync(Window window, string name) =>
        await window.Dispatcher.InvokeAsync(() => Capture(window, $"{name}.png"), DispatcherPriority.ApplicationIdle);

    private void Capture(Window window, string name)
    {
        var root = window.Content as FrameworkElement is { ActualWidth: > 200 } content && window is MainWindow
            ? content : (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var area = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
            context.DrawRectangle((Brush)Application.Current.FindResource("ApplicationBackgroundBrush"), null, area);
            context.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None }, null, area);
        }
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(Path.Combine(folder, name));
        encoder.Save(file);
    }
}
