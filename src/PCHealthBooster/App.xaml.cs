using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using PCHealthBooster.Services;
using Wpf.Ui.Appearance;

namespace PCHealthBooster;

public partial class App : Application
{
    public static string Version { get; } =
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    internal string? UiTestFolder { get; init; }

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

        var window = new MainWindow();
        MainWindow = window;
        if (UiTestFolder is not null) new UiSmokeTest(UiTestFolder).Attach(window);
        else SystemThemeWatcher.Watch(window);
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
