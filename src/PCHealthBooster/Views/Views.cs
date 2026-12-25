using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PCHealthBooster.Services;
using PCHealthBooster.ViewModels;

namespace PCHealthBooster.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        this.LoadOnce(new DashboardViewModel(new StorageHealthService(), new BatteryHealthService(), new CleanupService(), new StartupService(), new SystemInfo()));
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AppPage page }) (Application.Current.MainWindow as MainWindow)?.GoTo(page);
    }
}

public partial class CleanupView : UserControl
{
    public CleanupView()
    {
        InitializeComponent();
        this.LoadOnce(new CleanupViewModel(new CleanupService(), new Dialogs()));
    }
}

public partial class StartupView : UserControl
{
    public StartupView()
    {
        InitializeComponent();
        this.LoadOnce(new StartupViewModel(new StartupService()));
    }
}

public partial class PerformanceView : UserControl
{
    public PerformanceView()
    {
        InitializeComponent();
        this.LoadOnce(new PerformanceViewModel(new PowerService(), new PageFileService(), new Dialogs()));
    }
}

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        VersionText.Text = $"Version {App.Version}, by Sayvtech Solutions";
    }

    private void OnShowDocument(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string file }) return;
        var path = Path.Combine(AppContext.BaseDirectory, file);
        DocumentText.Text = File.Exists(path) ? File.ReadAllText(path) : $"{file} is missing. Reinstall the app to restore it.";
        DocumentCard.Visibility = Visibility.Visible;
        DocumentScroller.ScrollToTop();
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Log.Folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Log.Folder}\""))?.Dispose();
    }
}

internal static class PageExtensions
{
    /// <summary>Pages stay cached while the app is open. Data loads when first shown, and again if something it depends on changed.</summary>
    public static void LoadOnce(this UserControl page, PageViewModel model)
    {
        page.DataContext = model;
        page.Loaded += (_, _) => (page.DataContext as PageViewModel)?.LoadIfNeeded();
    }
}
