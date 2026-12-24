using System.Management;
using System.Runtime.InteropServices;

namespace PCHealthBooster.Services;

internal static class Wmi
{
    /// <summary>Runs an optional query. Many machines lack some providers, so failure is logged, not fatal.</summary>
    public static void Try(string what, Action query)
    {
        try { query(); }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            Log.Info($"{what} unavailable: {ex.Message.Trim()}");
        }
    }
}
