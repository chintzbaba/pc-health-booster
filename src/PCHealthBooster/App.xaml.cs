using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using PCHealthBooster.Services;
using Wpf.Ui.Appearance;

namespace PCHealthBooster;

public partial class App : Application
{
    public static string Version { get; } =
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    internal string? UiTestFolder { get; init; }

    private ResourceDictionary? _palette;

    /// <summary>Loads our own colours to match the Windows light or dark setting.</summary>
    private void ShowPalette(ApplicationTheme theme)
    {
        var name = theme == ApplicationTheme.Dark ? "Dark" : "Light";
        var next = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{name}.xaml") };
        Resources.MergedDictionaries.Add(next);
        if (_palette is not null) Resources.MergedDictionaries.Remove(_palette);
        _palette = next;
        // Dark teal under white text in light mode, light teal under dark text in dark mode.
        var accent = theme == ApplicationTheme.Dark ? Color.FromRgb(0x4C, 0xC7, 0xB6) : Color.FromRgb(0x0B, 0x6B, 0x60);
        ApplicationAccentColorManager.Apply(accent, accent, accent, accent);

        // The library's theme file copies the accent colour while loading, so load it again now the accent is right.
        for (var i = 0; i < Resources.MergedDictionaries.Count; i++)
        {
            var source = Resources.MergedDictionaries[i].Source;
            if (source?.ToString().Contains("wpf.ui;component/resources/theme/", StringComparison.OrdinalIgnoreCase) == true)
                Resources.MergedDictionaries[i] = new ResourceDictionary { Source = source };
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unexpected error", args.Exception);
            if (UiTestFolder is null)
                MessageBox.Show($"Something went wrong: {args.Exception.Message}\n\nDetails were saved to {Log.Folder}.",
                    "PC Health Booster", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            // If the window never opened, don't linger invisibly and block the next launch.
            if (MainWindow is not { IsLoaded: true }) Shutdown(1);
        };

        ShowPalette(ApplicationTheme.Light);
        ApplicationThemeManager.Changed += (theme, _) => ShowPalette(theme);

        var window = new MainWindow();
        MainWindow = window;
        if (UiTestFolder is not null) new UiSmokeTest(UiTestFolder).Attach(window);
        else SystemThemeWatcher.Watch(window, Wpf.Ui.Controls.WindowBackdropType.None, false);
        window.Show();
    }

    internal static void ActivateExisting()
    {
        using var current = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(current.ProcessName))
        {
            using (other)
            {
                if (other.Id == current.Id || other.MainWindowHandle == 0) continue;
                ShowWindow(other.MainWindowHandle, 9); // SW_RESTORE
                SetForegroundWindow(other.MainWindowHandle);
            }
        }
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
}
