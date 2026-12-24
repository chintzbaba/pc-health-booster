using PCHealthBooster.Models;

namespace PCHealthBooster.Services;

public enum Severity { Good, Attention, Critical }

public enum AppPage { Dashboard, Cleanup, Startup, Performance, About }

/// <param name="Page">Where the user can act on it; null when the fix is outside the app.</param>
public sealed record HealthIssue(Severity Severity, string Title, string Advice, AppPage? Page = null);

/// <summary>Turns raw measurements into a short list of things worth the user's attention.</summary>
public static class HealthEvaluator
{
    private const long Gb = 1L << 30;

    public static IReadOnlyList<HealthIssue> Evaluate(IReadOnlyList<StorageHealthInfo> drives, BatteryHealthInfo battery,
        DiskSpaceInfo systemDrive, MemoryInfo memory, long junkBytes, int enabledStartupApps)
    {
        var issues = new List<HealthIssue>();
        foreach (var d in drives)
        {
            if (d.IsFailurePredicted)
                issues.Add(new(Severity.Critical, $"{d.Model} may be failing", "Back up your files now and plan to replace this drive."));
            else if (d.HealthPercent < 50)
                issues.Add(new(Severity.Critical, $"{d.Model} is in poor health", "Back up your files and consider replacing this drive."));
            else if (d.HealthPercent < 70)
                issues.Add(new(Severity.Attention, $"{d.Model} is wearing out", "Keep regular backups and check it again in a few months."));

            var limit = d.MediaKind == MediaKind.Hdd ? 55 : 70;
            if (d.TemperatureCelsius >= limit)
                issues.Add(new(Severity.Attention, $"{d.Model} is running hot ({d.TemperatureCelsius:0} °C)", "Check that vents are clear and fans are working."));
        }

        if (systemDrive.TotalBytes > 0)
        {
            if (systemDrive.FreeBytes < 5 * Gb)
                issues.Add(new(Severity.Critical, $"Drive {systemDrive.Drive} is almost full", $"Only {ByteSize.Format(systemDrive.FreeBytes)} left. Windows needs free space to run and update.", AppPage.Cleanup));
            else if (systemDrive.UsedPercent >= 90)
                issues.Add(new(Severity.Attention, $"Drive {systemDrive.Drive} is {systemDrive.UsedPercent}% full", "Free up space to keep Windows running smoothly.", AppPage.Cleanup));
        }

        if (battery is { IsPresent: true, HealthPercent: < 45 })
            issues.Add(new(Severity.Attention, $"The battery holds only {battery.HealthPercent}% of its original charge", "Consider a replacement if it no longer lasts long enough."));
        if (memory.UsedPercent >= 90)
            issues.Add(new(Severity.Attention, $"Memory is {memory.UsedPercent}% full", "Close apps you aren't using, or turn off startup apps you don't need.", AppPage.Startup));
        if (enabledStartupApps > 8)
            issues.Add(new(Severity.Attention, $"{enabledStartupApps} apps start with Windows", "Turning off the ones you don't need makes sign-in faster.", AppPage.Startup));
        if (junkBytes >= Gb)
            issues.Add(new(Severity.Attention, $"{ByteSize.Format(junkBytes)} of unneeded files found", "They are safe to remove.", AppPage.Cleanup));

        return issues.OrderByDescending(i => i.Severity).ToList();
    }

    public static Severity Overall(IReadOnlyList<HealthIssue> issues) => issues.Count == 0 ? Severity.Good : issues.Max(i => i.Severity);
}
