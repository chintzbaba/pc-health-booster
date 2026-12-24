using System.IO;
using System.Runtime.InteropServices;
using PCHealthBooster.Services.Interop;

namespace PCHealthBooster.Services;

public sealed record MemoryInfo(long TotalBytes, long AvailableBytes)
{
    public int UsedPercent => TotalBytes > 0 ? (int)Math.Round(100.0 * (TotalBytes - AvailableBytes) / TotalBytes) : 0;
}

public sealed record DiskSpaceInfo(string Drive, long TotalBytes, long FreeBytes)
{
    public int UsedPercent => TotalBytes > 0 ? (int)Math.Round(100.0 * (TotalBytes - FreeBytes) / TotalBytes) : 0;
}

public interface ISystemInfo
{
    MemoryInfo GetMemory();
    DiskSpaceInfo GetSystemDrive();
}

public sealed class SystemInfo : ISystemInfo
{
    public MemoryInfo GetMemory() => ReadMemory();

    public static MemoryInfo ReadMemory()
    {
        var status = new NativeMethods.MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        return NativeMethods.GlobalMemoryStatusEx(ref status) ? new((long)status.TotalPhys, (long)status.AvailPhys) : new(0, 0);
    }

    public DiskSpaceInfo GetSystemDrive()
    {
        var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\");
        return new(drive.Name.TrimEnd('\\'), drive.TotalSize, drive.AvailableFreeSpace);
    }
}
