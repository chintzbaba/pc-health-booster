using System.IO;
using System.Management;
using Microsoft.Win32;

namespace PCHealthBooster.Services;

/// <param name="InitialMb">Custom minimum on the system drive; null when Windows chooses the size.</param>
public sealed record PageFileState(bool IsAutomatic, int? InitialMb, int? MaximumMb, int AllocatedMb, int InUseMb,
    int TotalRamMb, int FreeDiskMb);

public interface IPageFileService
{
    PageFileState Read();
    void SetAutomatic();
    void SetCustom(int initialMb, int maximumMb);
}

/// <summary>Virtual memory settings. Edits the same PagingFiles value as Windows' own dialog; takes effect after a restart.</summary>
public sealed class PageFileService : IPageFileService
{
    private const string KeyPath = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    private const string ValueName = "PagingFiles";
    private const string Automatic = @"?:\pagefile.sys";

    private static readonly string SystemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

    public PageFileState Read()
    {
        var entries = ReadEntries();
        var custom = ParseCustom(entries, SystemDrive);
        int allocated = 0, used = 0;
        Wmi.Try("page file usage", () =>
        {
            using var searcher = new ManagementObjectSearcher("SELECT AllocatedBaseSize, CurrentUsage FROM Win32_PageFileUsage");
            foreach (ManagementObject o in searcher.Get())
            {
                allocated += Convert.ToInt32(o["AllocatedBaseSize"] ?? 0);
                used += Convert.ToInt32(o["CurrentUsage"] ?? 0);
            }
        });
        return new(IsAutomatic(entries), custom?.Initial, custom?.Maximum, allocated, used,
            (int)(SystemInfo.ReadMemory().TotalBytes >> 20), (int)(new DriveInfo(SystemDrive).AvailableFreeSpace >> 20));
    }

    public void SetAutomatic() => WriteEntries([Automatic]);

    public void SetCustom(int initialMb, int maximumMb)
    {
        if (Validate(initialMb, maximumMb, Read()) is { } problem) throw new ArgumentException(problem);
        WriteEntries(WithCustom(ReadEntries(), SystemDrive, initialMb, maximumMb));
    }

    internal static bool IsAutomatic(string[] entries) => entries.Any(e => e.StartsWith("?:", StringComparison.Ordinal));

    internal static (int Initial, int Maximum)? ParseCustom(string[] entries, string drive)
    {
        var entry = entries.FirstOrDefault(e => e.StartsWith(drive, StringComparison.OrdinalIgnoreCase));
        var parts = entry?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts?.Length >= 3 && int.TryParse(parts[^2], out var min) && int.TryParse(parts[^1], out var max) && max > 0
            ? (min, max) : null; // "0 0" means Windows picks the size for this drive
    }

    /// <summary>Replaces the system drive's entry and keeps page files the user set up on other drives.</summary>
    internal static string[] WithCustom(string[] entries, string drive, int initialMb, int maximumMb) =>
    [
        $"{drive}pagefile.sys {initialMb} {maximumMb}",
        .. entries.Where(e => e.Length > 0 && !e.StartsWith("?:", StringComparison.Ordinal) && !e.StartsWith(drive, StringComparison.OrdinalIgnoreCase))
    ];

    /// <summary>Returns a message for the user, or null if the sizes are safe.</summary>
    internal static string? Validate(int initialMb, int maximumMb, PageFileState state)
    {
        const int minimum = 1024, diskReserve = 5 * 1024;
        var ceiling = Math.Max(state.TotalRamMb * 3L, 4096);
        var room = (long)state.FreeDiskMb + state.AllocatedMb - diskReserve;
        if (initialMb < minimum) return $"The minimum must be at least {minimum:N0} MB, or Windows may become unstable.";
        if (maximumMb < initialMb) return "The maximum can't be smaller than the minimum.";
        if (maximumMb > ceiling) return $"The maximum can't be more than {ceiling:N0} MB (three times your memory).";
        if (maximumMb > room) return $"Not enough free disk space. The most you can use is {Math.Max(room, 0):N0} MB.";
        return null;
    }

    private static string[] ReadEntries()
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName) as string[] ?? [];
    }

    private static void WriteEntries(string[] entries)
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath, writable: true)
            ?? throw new InvalidOperationException("Windows memory settings were not found.");
        key.SetValue(ValueName, entries, RegistryValueKind.MultiString);
        Log.Info($"Page file set to: {string.Join(" | ", entries)}");
    }
}
