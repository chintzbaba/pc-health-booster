using System.IO;
using PCHealthBooster.Services;

namespace PCHealthBooster;

public static class Program
{
    /// <summary>
    /// --selftest report.json: read-only check of every service, no window.
    /// --uitest folder: opens every page and saves screenshots. Both return 0 on success.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--selftest", var report]) return SelfTestRunner.Run(report);

        using var single = new Mutex(true, @"Local\PCHealthBooster.SingleInstance", out var first);
        if (!first)
        {
            App.ActivateExisting();
            return 0;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Fatal error", e.ExceptionObject as Exception ?? new InvalidOperationException("Unknown"));
        Log.Info($"Started version {App.Version}");
        var app = new App { UiTestFolder = args is ["--uitest", var folder] ? Path.GetFullPath(folder) : null };
        app.InitializeComponent();
        return app.Run();
    }
}
