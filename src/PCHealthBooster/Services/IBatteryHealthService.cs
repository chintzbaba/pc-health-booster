using PCHealthBooster.Models;

namespace PCHealthBooster.Services;

public interface IBatteryHealthService
{
    /// <summary>Returns battery health; IsPresent = false on desktops. Never throws for "no battery".</summary>
    Task<BatteryHealthInfo> GetBatteryHealthAsync(CancellationToken ct = default);
}
