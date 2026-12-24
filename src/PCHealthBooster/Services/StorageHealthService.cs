using System.Management;
using PCHealthBooster.Models;
using PCHealthBooster.Services.Interop;

namespace PCHealthBooster.Services;

public sealed class StorageHealthService : IStorageHealthService
{
    public Task<IReadOnlyList<StorageHealthInfo>> GetAllDrivesHealthAsync(CancellationToken ct = default) =>
        Task.Run<IReadOnlyList<StorageHealthInfo>>(() =>
        {
            var windowsData = ReadWindowsDisks();
            var smartData = ReadSmart();
            var results = new List<StorageHealthInfo>();

            using var searcher = new ManagementObjectSearcher(@"root\CIMV2",
                "SELECT DeviceID, Model, InterfaceType, Size, PNPDeviceID, Index FROM Win32_DiskDrive");
            foreach (ManagementObject disk in searcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                var index = Convert.ToUInt32(disk["Index"] ?? 0u);
                var pnpId = disk["PNPDeviceID"]?.ToString() ?? "";
                var windows = windowsData.GetValueOrDefault(index);
                // WMI names each SMART instance after the disk's PNP id plus an instance suffix ("..._0").
                var smart = pnpId.Length == 0 ? null : smartData
                    .FirstOrDefault(s => s.Key.StartsWith(pnpId, StringComparison.OrdinalIgnoreCase)).Value;
                var nvme = windows is null or { IsNvme: true } ? ReadNvme(index) : null;
                var verdict = StorageAssessment.Combine(windows, nvme, smart);

                results.Add(new StorageHealthInfo
                {
                    DeviceId = disk["DeviceID"]?.ToString() ?? $"Disk {index}",
                    Model = disk["Model"]?.ToString()?.Trim() ?? "Unknown drive",
                    SizeBytes = Convert.ToInt64(disk["Size"] ?? 0L),
                    MediaKind = nvme is not null ? MediaKind.NvmeSsd : windows?.Media ?? MediaKind.Unknown,
                    ConnectionKind = windows?.IsExternal ?? disk["InterfaceType"]?.ToString() == "USB"
                        ? ConnectionKind.External : ConnectionKind.Internal,
                    HealthPercent = verdict.HealthPercent,
                    WindowsReportsHealthy = windows?.HealthStatus == 0,
                    IsFailurePredicted = verdict.Failing,
                    TemperatureCelsius = verdict.Temperature,
                    PowerOnHours = verdict.PowerOnHours,
                    PowerCycleCount = verdict.PowerCycles,
                    DataSourceNote = verdict.Source
                });
            }
            return results;
        }, ct);

    private static Dictionary<uint, WindowsDiskData> ReadWindowsDisks()
    {
        var map = new Dictionary<uint, WindowsDiskData>();
        Wmi.Try("storage provider", () =>
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk");
            foreach (ManagementObject disk in searcher.Get())
            {
                if (!uint.TryParse(disk["DeviceId"]?.ToString(), out var index)) continue;
                var bus = Convert.ToInt32(disk["BusType"] ?? 0);
                var media = bus == 17 ? MediaKind.NvmeSsd : Convert.ToInt32(disk["MediaType"] ?? 0) switch
                {
                    3 => MediaKind.Hdd,
                    4 => MediaKind.Ssd,
                    _ => MediaKind.Unknown
                };
                var data = new WindowsDiskData(media, bus, Convert.ToInt32(disk["HealthStatus"] ?? 5));
                Wmi.Try("reliability counters", () =>
                {
                    foreach (ManagementObject c in disk.GetRelated("MSFT_StorageReliabilityCounter"))
                        data = data with
                        {
                            Wear = c["Wear"] is { } w ? Convert.ToInt32(w) : null,
                            Temperature = c["Temperature"] is { } t ? Convert.ToInt32(t) : null,
                            PowerOnHours = c["PowerOnHours"] is { } h ? Convert.ToInt64(h) : null
                        };
                });
                map[index] = data;
            }
        });
        return map;
    }

    private static Dictionary<string, SmartData> ReadSmart()
    {
        var map = new Dictionary<string, SmartData>(StringComparer.OrdinalIgnoreCase);
        Wmi.Try("SMART status", () =>
        {
            using var status = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus");
            foreach (ManagementObject s in status.Get())
                map[s["InstanceName"]?.ToString() ?? ""] = new SmartData(new Dictionary<int, long>(), s["PredictFailure"] as bool?);
        });
        Wmi.Try("SMART attributes", () =>
        {
            using var data = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData");
            foreach (ManagementObject d in data.Get())
            {
                var key = d["InstanceName"]?.ToString() ?? "";
                map[key] = new SmartData(SmartParser.ParseAttributes(d["VendorSpecific"] as byte[]), map.GetValueOrDefault(key)?.PredictFailure);
            }
        });
        map.Remove("");
        return map;
    }

    private static NvmeHealthLog? ReadNvme(uint index)
    {
        using var handle = NativeMethods.CreateFile($@"\\.\PhysicalDrive{index}",
            NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE, NativeMethods.FILE_SHARE_READ_WRITE, 0,
            NativeMethods.OPEN_EXISTING, 0, 0);
        if (handle.IsInvalid) return null;

        // 50 = device-protocol-specific, 49 = adapter-protocol-specific; drivers differ in which they answer.
        foreach (var propertyId in new uint[] { 50, 49 })
        {
            var query = NvmeHealthLog.BuildQuery(propertyId);
            var reply = new byte[NvmeHealthLog.BufferSize];
            if (NativeMethods.DeviceIoControl(handle, NativeMethods.IOCTL_STORAGE_QUERY_PROPERTY,
                    query, query.Length, reply, reply.Length, out _, 0) && NvmeHealthLog.FromReply(reply) is { } log)
                return log;
        }
        return null;
    }
}
