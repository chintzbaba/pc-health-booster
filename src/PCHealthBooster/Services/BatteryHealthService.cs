using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using PCHealthBooster.Models;

namespace PCHealthBooster.Services;

/// <summary>
/// Win32_Battery (live charge/status) + `powercfg /batteryreport /xml` (design vs full-charge capacity).
/// XML interpretation lives in BatteryReportParser so it can be unit-tested.
/// </summary>
public sealed class BatteryHealthService : IBatteryHealthService
{
    public async Task<BatteryHealthInfo> GetBatteryHealthAsync(CancellationToken ct = default)
    {
        var wmiInfo = QueryWin32Battery();
        if (wmiInfo is null)
            return new BatteryHealthInfo { IsPresent = false, Status = "Not present" };

        var xml = await TryRunBatteryReportAsync(ct);
        var (design, fullCharge) = BatteryReportParser.ParseCapacities(xml);

        return new BatteryHealthInfo
        {
            IsPresent = true,
            DesignCapacityMwh = design,
            FullChargeCapacityMwh = fullCharge,
            HealthPercent = BatteryReportParser.ComputeHealthPercent(design, fullCharge),
            CurrentChargePercent = wmiInfo.Value.ChargePercent,
            Status = wmiInfo.Value.Status
        };
    }

    private readonly record struct WmiBatteryInfo(int ChargePercent, string Status);

    private static WmiBatteryInfo? QueryWin32Battery()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery");

            foreach (ManagementObject battery in searcher.Get())
            {
                var charge = battery["EstimatedChargeRemaining"] is not null
                    ? Convert.ToInt32(battery["EstimatedChargeRemaining"])
                    : 0;

                var statusCode = battery["BatteryStatus"] is not null
                    ? Convert.ToInt32(battery["BatteryStatus"])
                    : 0;

                var status = statusCode switch
                {
                    1 => "Discharging",
                    2 => "On AC power",
                    3 => "Fully charged",
                    4 => "Low",
                    5 => "Critical",
                    6 or 7 or 8 or 9 => "Charging",
                    11 => "Partially charged",
                    _ => "Unknown"
                };

                return new WmiBatteryInfo(charge, status);
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            // WMI battery class unavailable: treat as "no battery" rather than crash.
        }

        return null;
    }

    private static async Task<string?> TryRunBatteryReportAsync(CancellationToken ct)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"pchb_battery_{Guid.NewGuid():N}.xml");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powercfg",
                Arguments = $"/batteryreport /xml /output \"{tempPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(psi);
            if (process is null) return null;

            await process.WaitForExitAsync(ct);

            return File.Exists(tempPath) ? await File.ReadAllTextAsync(tempPath, ct) : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // powercfg missing or access denied: degrade to "capacity unknown".
            return null;
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
        }
    }
}
