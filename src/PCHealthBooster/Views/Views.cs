using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PCHealthBooster.Services;
using PCHealthBooster.ViewModels;

namespace PCHealthBooster.Views;

public partial class DashboardView : Page
{
    public DashboardView()
    {
        InitializeComponent();
        this.LoadOnce(new DashboardViewModel(new StorageHealthService(), new BatteryHealthService(), new CleanupService(), new StartupService(), new SystemInfo()));
    }

    private void OnFix(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AppPage page }) (Application.Current.MainWindow as MainWindow)?.GoTo(page);
    }
}

public partial class CleanupView : Page
{
    public CleanupView()
    {
        InitializeComponent();
        this.LoadOnce(new CleanupViewModel(new CleanupService(), new Dialogs()));
    }
}

public partial class StartupView : Page
{
    public StartupView()
    {
        InitializeComponent();
        this.LoadOnce(new StartupViewModel(new StartupService()));
    }
}

public partial class PerformanceView : Page
{
    public PerformanceView()
    {
        InitializeComponent();
        this.LoadOnce(new PerformanceViewModel(new PowerService(), new PageFileService(), new Dialogs()));
    }
}

public partial class AboutView : Page
{
    public AboutView()
    {
        InitializeComponent();
        VersionText.Text = $"Version {App.Version}";
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Log.Folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Log.Folder}\""))?.Dispose();
    }
}

internal static class PageExtensions
{
    /// <summary>Pages stay cached while the app is open, so load data only the first time each is shown.</summary>
    public static void LoadOnce(this Page page, PageViewModel model)
    {
        page.DataContext = model;
        page.Loaded += OnLoaded;

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            page.Loaded -= OnLoaded;
            model.LoadCommand.Execute(null);
        }
    }
}
