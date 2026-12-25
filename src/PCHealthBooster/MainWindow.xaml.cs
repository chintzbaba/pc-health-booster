using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PCHealthBooster.Services;
using PCHealthBooster.Views;
using Wpf.Ui.Controls;

namespace PCHealthBooster;

public partial class MainWindow : FluentWindow
{
    private readonly Dictionary<AppPage, UserControl> _pages = [];

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => GoTo(AppPage.Dashboard);
    }

    internal object? CurrentPage => Host.Content;

    public void GoTo(AppPage page)
    {
        if (!_pages.TryGetValue(page, out var view))
            _pages[page] = view = page switch
            {
                AppPage.Cleanup => new CleanupView(),
                AppPage.Startup => new StartupView(),
                AppPage.Performance => new PerformanceView(),
                AppPage.About => new AboutView(),
                _ => new DashboardView()
            };
        Host.Content = view;
        Scroller.ScrollToTop();
        foreach (var item in UiSmokeTest.Find<RadioButton>(this))
            if (item.CommandParameter is AppPage target && target == page) item.IsChecked = true;
    }

    private void OnNavigate(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { CommandParameter: AppPage page }) GoTo(page);
    }

    private void OnDrag(object sender, MouseButtonEventArgs e) => DragMove();
}
