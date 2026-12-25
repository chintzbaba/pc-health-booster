using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace PCHealthBooster.Services;

public enum StartupSource { UserRun, MachineRun, MachineRun32, UserFolder, CommonFolder }

public sealed record StartupEntry(string Name, string Command, StartupSource Source, bool IsEnabled, string Publisher, bool TargetMissing,
    string? Executable = null, string? Description = null)
{
    private static readonly string[] Launchers =
        ["cmd", "powershell", "pwsh", "rundll32", "wscript", "cscript", "mshta", "explorer", "conhost", "java", "javaw", "python", "pythonw"];

    /// <summary>The program's own description when it has a useful one; registry names are often codes.</summary>
    public string FriendlyName
    {
        get
        {
            var name = Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? Name[..^4] : Name;
            var program = System.IO.Path.GetFileNameWithoutExtension(Executable ?? "");
            return string.IsNullOrWhiteSpace(Description) || Description.Length > 60
                || Description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || program.Equals("Update", StringComparison.OrdinalIgnoreCase)
                || Launchers.Contains(program, StringComparer.OrdinalIgnoreCase)
                ? name : Description;
        }
    }

    public bool IsAllUsers => Source is not (StartupSource.UserRun or StartupSource.UserFolder);
}

public interface IStartupService
{
    Task<IReadOnlyList<StartupEntry>> GetEntriesAsync();
    void SetEnabled(StartupEntry entry, bool enabled);
}

/// <summary>
/// Lists sign-in apps and toggles them through the same StartupApproved values Task Manager uses,
/// so nothing is deleted and every change can be undone here or in Task Manager.
/// </summary>
public sealed class StartupService : IStartupService
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public Task<IReadOnlyList<StartupEntry>> GetEntriesAsync() => Task.Run<IReadOnlyList<StartupEntry>>(() =>
    {
        var entries = new List<StartupEntry>();
        ReadRun(entries, StartupSource.UserRun, Run);
        ReadRun(entries, StartupSource.MachineRun, Run);
        ReadRun(entries, StartupSource.MachineRun32, Run32);
        ReadFolder(entries, StartupSource.UserFolder, Environment.SpecialFolder.Startup);
        ReadFolder(entries, StartupSource.CommonFolder, Environment.SpecialFolder.CommonStartup);
        return entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    });

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        using var hive = OpenHive(entry.Source);
        using var key = hive.CreateSubKey(ApprovedPath(entry.Source), writable: true);
        key.SetValue(entry.Name, BuildState(enabled, DateTime.UtcNow), RegistryValueKind.Binary);
        Log.Info($"Startup '{entry.Name}' ({entry.Source}) {(enabled ? "enabled" : "disabled")}");
    }

    private static RegistryKey OpenHive(StartupSource source) => RegistryKey.OpenBaseKey(
        source is StartupSource.UserRun or StartupSource.UserFolder ? RegistryHive.CurrentUser : RegistryHive.LocalMachine,
        RegistryView.Registry64);

    private static string ApprovedPath(StartupSource source) => Approved + source switch
    {
        StartupSource.MachineRun32 => "Run32",
        StartupSource.UserFolder or StartupSource.CommonFolder => "StartupFolder",
        _ => "Run"
    };

    private static void ReadRun(List<StartupEntry> entries, StartupSource source, string path)
    {
        using var hive = OpenHive(source);
        using var key = hive.OpenSubKey(path);
        if (key is null) return;
        using var approved = hive.OpenSubKey(ApprovedPath(source));
        foreach (var name in key.GetValueNames().Where(n => n.Length > 0))
            if (key.GetValue(name) is string command && command.Length > 0)
                entries.Add(Create(name, command, source, approved, ExtractExecutable(command)));
    }

    private static void ReadFolder(List<StartupEntry> entries, StartupSource source, Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder);
        if (!Directory.Exists(path)) return;
        using var hive = OpenHive(source);
        using var approved = hive.OpenSubKey(ApprovedPath(source));
        foreach (var file in Directory.EnumerateFiles(path))
            if (!Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                entries.Add(Create(Path.GetFileName(file), file, source, approved, file));
    }

    private static StartupEntry Create(string name, string command, StartupSource source, RegistryKey? approved, string? executable)
    {
        var publisher = "";
        string? description = null;
        var exists = executable is not null && File.Exists(executable);
        if (exists)
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(executable!);
                publisher = info.CompanyName?.Trim() ?? "";
                description = info.FileDescription?.Trim();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        // A bare name such as "rundll32.exe" is resolved by Windows, so only full paths can be called missing.
        var missing = !exists && executable is not null && Path.IsPathFullyQualified(executable);
        return new(name, command, source, IsApproved(approved?.GetValue(name) as byte[]), publisher, missing, exists ? executable : null, description);
    }

    /// <summary>No value means never toggled (enabled); otherwise an odd first byte means disabled.</summary>
    internal static bool IsApproved(byte[]? state) => state is not { Length: > 0 } || (state[0] & 1) == 0;

    /// <summary>12 bytes: state flag, then the time it was disabled as a FILETIME (zero when enabled).</summary>
    internal static byte[] BuildState(bool enabled, DateTime utcNow)
    {
        var state = new byte[12];
        state[0] = enabled ? (byte)2 : (byte)3;
        if (!enabled) BinaryPrimitives.WriteInt64LittleEndian(state.AsSpan(4), utcNow.ToFileTimeUtc());
        return state;
    }

    /// <summary>Gets the program path out of a Run command line, which may be quoted, unquoted with spaces, or have arguments.</summary>
    internal static string? ExtractExecutable(string command)
    {
        var text = Environment.ExpandEnvironmentVariables(command).Trim();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }
        var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        while (exe >= 0 && exe + 4 < text.Length && !char.IsWhiteSpace(text[exe + 4]))
            exe = text.IndexOf(".exe", exe + 4, StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? text[..(exe + 4)] : text.Split(' ', 2)[0] is { Length: > 0 } first ? first : null;
    }
}
