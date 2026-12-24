using PCHealthBooster.Services;
using PCHealthBooster.Views;
using Wpf.Ui.Controls;

namespace PCHealthBooster;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => GoTo(AppPage.Dashboard);
    }

    internal object? CurrentPage { get; private set; }

    public void GoTo(AppPage page) => Navigation.Navigate(page switch
    {
        AppPage.Cleanup => typeof(CleanupView),
        AppPage.Startup => typeof(StartupView),
        AppPage.Performance => typeof(PerformanceView),
        AppPage.About => typeof(AboutView),
        _ => typeof(DashboardView)
    });

    private void OnNavigated(NavigationView sender, NavigatedEventArgs args) => CurrentPage = args.Page;
}
