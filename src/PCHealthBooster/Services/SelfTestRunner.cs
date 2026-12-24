using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PCHealthBooster.Services;

/// <summary>Headless, read-only check of every service on the real machine. Used by CI on the binary that ships.</summary>
internal static class SelfTestRunner
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static int Run(string outputPath)
    {
        var report = new Dictionary<string, object?> { ["os"] = Environment.OSVersion.VersionString };
        try
        {
            Task.Run(async () =>
            {
                report["drives"] = await new StorageHealthService().GetAllDrivesHealthAsync();
                report["battery"] = await new BatteryHealthService().GetBatteryHealthAsync();
                report["memory"] = SystemInfo.ReadMemory();
                report["systemDrive"] = new SystemInfo().GetSystemDrive();
                report["power"] = new PowerService().Read();
                report["pageFile"] = new PageFileService().Read();
                report["startup"] = await new StartupService().GetEntriesAsync();
                var cleanup = new CleanupService();
                var scans = new Dictionary<string, CleanupScan>();
                foreach (var category in cleanup.GetCategories()) scans[category.Id] = await cleanup.ScanAsync(category);
                report["cleanup"] = scans;
            }).GetAwaiter().GetResult();
        }
        catch (Exception ex) { report["error"] = ex.ToString(); }

        File.WriteAllText(outputPath, JsonSerializer.Serialize(report, Options));
        return report.ContainsKey("error") ? 1 : 0;
    }
}
