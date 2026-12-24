using PCHealthBooster.Models;

namespace PCHealthBooster.Services;

public interface IStorageHealthService
{
    /// <summary>
    /// Enumerates all physical disks (internal and external) and returns a best-effort health
    /// snapshot for each. A disk that can't be queried is returned with HealthPercent = null.
    /// </summary>
    Task<IReadOnlyList<StorageHealthInfo>> GetAllDrivesHealthAsync(CancellationToken ct = default);
}
