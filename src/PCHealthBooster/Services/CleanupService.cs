using System.Diagnostics;
using System.IO;
using PCHealthBooster.Services.Interop;

namespace PCHealthBooster.Services;

/// <param name="MinAge">Only files untouched for at least this long are removed.</param>
public sealed record CleanupTarget(string Root, TimeSpan MinAge, string[]? ExcludedFolders = null);

public sealed record CleanupCategory(string Id, string Name, string Description, bool SelectedByDefault,
    IReadOnlyList<CleanupTarget> Targets, string? BlockingProcess = null)
{
    public const string RecycleBinId = "recycle-bin";
}

public sealed record CleanupScan(long Bytes, long Files);

public sealed record CleanupResult(long BytesFreed, long FilesDeleted, long FilesSkipped, string? Note = null);

public interface ICleanupService
{
    IReadOnlyList<CleanupCategory> GetCategories();
    Task<CleanupScan> ScanAsync(CleanupCategory category, CancellationToken ct = default);
    Task<CleanupResult> CleanAsync(CleanupCategory category, CancellationToken ct = default);
}

/// <summary>
/// Finds and deletes disposable files. Rules: never follow links, never touch a protected folder,
/// never delete recently used files, and skip (don't force) anything that is locked.
/// </summary>
public sealed class CleanupService : ICleanupService
{
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    private static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

    public IReadOnlyList<CleanupCategory> GetCategories()
    {
        var local = Folder(Environment.SpecialFolder.LocalApplicationData);
        var windows = Folder(Environment.SpecialFolder.Windows);
        var programData = Folder(Environment.SpecialFolder.CommonApplicationData);

        var categories = new List<CleanupCategory>
        {
            // .net holds the unpacked files of other single-file .NET apps that may be running.
            new("user-temp", "Temporary files", "Leftovers from apps and installers, older than a day", true,
                [new(Path.GetTempPath(), Day, [".net"])]),
            new("windows-temp", "Windows temporary files", "System leftovers, older than a day", true,
                [new(Path.Combine(windows, "Temp"), Day)])
        };

        AddBrowser("chrome", "Google Chrome", ChromiumCaches(Path.Combine(local, @"Google\Chrome\User Data")));
        AddBrowser("msedge", "Microsoft Edge", ChromiumCaches(Path.Combine(local, @"Microsoft\Edge\User Data")));
        AddBrowser("brave", "Brave", ChromiumCaches(Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data")));
        AddBrowser("firefox", "Mozilla Firefox", SubFolders(Path.Combine(local, @"Mozilla\Firefox\Profiles"))
            .Select(p => Path.Combine(p, "cache2")));

        categories.Add(new("shader-cache", "Graphics shader cache", "Rebuilt automatically by games and apps", true,
            [new(Path.Combine(local, "D3DSCache"), Day)]));
        categories.Add(new("crash-reports", "Old crash reports", "Error reports and memory dumps older than a week", false,
        [
            new(Path.Combine(local, "CrashDumps"), 7 * Day),
            new(Path.Combine(windows, "Minidump"), 7 * Day),
            new(Path.Combine(programData, @"Microsoft\Windows\WER\ReportArchive"), 7 * Day),
            new(Path.Combine(programData, @"Microsoft\Windows\WER\ReportQueue"), 7 * Day)
        ]));
        categories.Add(new("windows-update", "Windows Update downloads", "Installer files older than 10 days; Windows downloads them again if needed", false,
            [new(Path.Combine(windows, @"SoftwareDistribution\Download"), 10 * Day)]));
        categories.Add(new(CleanupCategory.RecycleBinId, "Recycle Bin", "Permanently deletes everything in the Recycle Bin", false, []));
        return categories;

        void AddBrowser(string process, string name, IEnumerable<string> folders)
        {
            var targets = folders.Where(Directory.Exists).Select(f => new CleanupTarget(f, TimeSpan.Zero)).ToList();
            if (targets.Count > 0)
                categories.Add(new($"browser-{process}", $"{name} cache",
                    "Stored page files only; history, passwords and sign-ins are kept", true, targets, process));
        }
    }

    private static IEnumerable<string> ChromiumCaches(string userData) =>
        SubFolders(userData)
            .Where(p => Path.GetFileName(p) is var n && (n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal)))
            .SelectMany(p => new[] { "Cache", "Code Cache", "GPUCache" }.Select(c => Path.Combine(p, c)));

    private static IEnumerable<string> SubFolders(string path)
    {
        try { return Directory.Exists(path) ? Directory.GetDirectories(path) : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    public Task<CleanupScan> ScanAsync(CleanupCategory category, CancellationToken ct = default) => Task.Run(() =>
    {
        if (category.Id == CleanupCategory.RecycleBinId) return QueryRecycleBin();

        long bytes = 0, files = 0;
        foreach (var target in category.Targets.Where(IsUsable))
            foreach (var file in EnumerateFiles(target, null, ct))
            {
                bytes += file.Length;
                files++;
            }
        return new CleanupScan(bytes, files);
    }, ct);

    public Task<CleanupResult> CleanAsync(CleanupCategory category, CancellationToken ct = default) => Task.Run(() =>
    {
        if (category.Id == CleanupCategory.RecycleBinId) return EmptyRecycleBin();
        if (category.BlockingProcess is { } process && IsRunning(process))
            return new CleanupResult(0, 0, 0, $"Skipped {category.Name}: close the browser first.");

        long bytes = 0, deleted = 0, skipped = 0;
        foreach (var target in category.Targets.Where(IsUsable))
        {
            var folders = new List<string>();
            foreach (var file in EnumerateFiles(target, folders, ct))
            {
                try
                {
                    var length = file.Length;
                    if (file.IsReadOnly) file.IsReadOnly = false;
                    file.Delete();
                    bytes += length;
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; }
            }
            // Deepest first, so parents become empty after their children. Delete(false) refuses non-empty folders.
            for (var i = folders.Count - 1; i >= 0; i--)
            {
                try { if (OldEnough(new DirectoryInfo(folders[i]).CreationTimeUtc, target.MinAge)) Directory.Delete(folders[i], false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        Log.Info($"Cleaned {category.Id}: {deleted} files, {bytes} bytes, {skipped} skipped");
        return new CleanupResult(bytes, deleted, skipped);
    }, ct);

    private static bool IsRunning(string process)
    {
        var found = Process.GetProcessesByName(process);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    private static bool IsUsable(CleanupTarget target)
    {
        if (!Directory.Exists(target.Root)) return false;
        if (IsSafeRoot(target.Root) && !File.GetAttributes(target.Root).HasFlag(FileAttributes.ReparsePoint)) return true;
        Log.Info($"Refused to clean unsafe folder: {target.Root}");
        return false;
    }

    /// <summary>
    /// Guards against a misconfigured %TEMP% (for example C:\ or the user's Documents):
    /// refuses drive roots, protected folders, anything containing one, and anything inside personal folders.
    /// </summary>
    internal static bool IsSafeRoot(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return false;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase)) return false;

        string[] personal =
        [
            Folder(Environment.SpecialFolder.DesktopDirectory), Folder(Environment.SpecialFolder.MyDocuments),
            Folder(Environment.SpecialFolder.MyPictures), Folder(Environment.SpecialFolder.MyMusic), Folder(Environment.SpecialFolder.MyVideos),
            Path.Combine(Folder(Environment.SpecialFolder.UserProfile), "Downloads"),
            Folder(Environment.SpecialFolder.ProgramFiles), Folder(Environment.SpecialFolder.ProgramFilesX86),
            Folder(Environment.SpecialFolder.System)
        ];
        string[] system =
        [
            Folder(Environment.SpecialFolder.Windows), Folder(Environment.SpecialFolder.UserProfile),
            Folder(Environment.SpecialFolder.LocalApplicationData), Folder(Environment.SpecialFolder.ApplicationData),
            Folder(Environment.SpecialFolder.CommonApplicationData)
        ];
        return !personal.Concat(system).Where(p => p.Length > 0).Any(p => Contains(full, p))
            && !personal.Where(p => p.Length > 0).Any(p => Contains(p, full));

        static bool Contains(string parent, string child) =>
            (child + '\\').StartsWith(Path.TrimEndingDirectorySeparator(parent) + '\\', StringComparison.OrdinalIgnoreCase);
    }

    private static bool OldEnough(DateTime utc, TimeSpan minAge) => DateTime.UtcNow - utc >= minAge;

    private static IEnumerable<FileInfo> EnumerateFiles(CleanupTarget target, List<string>? folders, CancellationToken ct)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(target.Root));

        while (pending.TryPop(out var folder))
        {
            ct.ThrowIfCancellationRequested();
            FileSystemInfo[] entries;
            try { entries = folder.GetFileSystemInfos("*", options); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            foreach (var entry in entries)
            {
                if (entry is DirectoryInfo sub)
                {
                    if (target.ExcludedFolders?.Contains(sub.Name, StringComparer.OrdinalIgnoreCase) == true) continue;
                    folders?.Add(sub.FullName);
                    pending.Push(sub);
                }
                // Freshly extracted files keep an old write time, so the creation time has to be old too.
                else if (entry is FileInfo file && OldEnough(file.LastWriteTimeUtc, target.MinAge) && OldEnough(file.CreationTimeUtc, target.MinAge))
                    yield return file;
            }
        }
    }

    private static CleanupScan QueryRecycleBin()
    {
        var info = new NativeMethods.SHQUERYRBINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.SHQUERYRBINFO>() };
        return NativeMethods.SHQueryRecycleBin(null, ref info) == 0 ? new(info.Bytes, info.Items) : new(0, 0);
    }

    private static CleanupResult EmptyRecycleBin()
    {
        var before = QueryRecycleBin();
        if (before.Files == 0) return new(0, 0, 0);
        const uint silent = 0x1 | 0x2 | 0x4; // no confirmation (we asked already), no progress window, no sound
        var hr = NativeMethods.SHEmptyRecycleBin(0, null, silent);
        var after = QueryRecycleBin();
        return new(before.Bytes - after.Bytes, before.Files - after.Files, after.Files,
            hr == 0 ? null : "Some items in the Recycle Bin could not be removed.");
    }
}
