using System.Runtime.InteropServices;
using System.Text;
using PCHealthBooster.Services.Interop;

namespace PCHealthBooster.Services;

public enum PowerMode { Efficiency, Balanced, Performance }

public sealed record PowerPlan(Guid Id, string Name);

/// <param name="Mode">Null when this PC or the active plan does not support power modes.</param>
public sealed record PowerState(IReadOnlyList<PowerPlan> Plans, Guid ActivePlan, PowerMode? Mode);

public interface IPowerService
{
    PowerState Read();
    void SetPlan(Guid id);
    void SetMode(PowerMode mode);
}

/// <summary>Power plans, plus the "Power mode" setting shown in Windows Settings.</summary>
public sealed class PowerService : IPowerService
{
    private static readonly Guid BalancedPlan = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    private static readonly Dictionary<PowerMode, Guid> Overlays = new()
    {
        [PowerMode.Efficiency] = new("961cc777-2547-4f9d-8174-7d86181b8a7a"),
        [PowerMode.Balanced] = Guid.Empty,
        [PowerMode.Performance] = new("ded574b5-45a0-4f42-8737-46345c09c238")
    };

    public PowerState Read()
    {
        var active = ActivePlan();
        return new(ReadPlans(), active, active == BalancedPlan ? ReadMode() : null);
    }

    public void SetPlan(Guid id)
    {
        Check(NativeMethods.PowerSetActiveScheme(0, ref id));
        Log.Info($"Power plan set to {id}");
    }

    public void SetMode(PowerMode mode)
    {
        Check(NativeMethods.PowerSetActiveOverlayScheme(Overlays[mode]));
        Log.Info($"Power mode set to {mode}");
    }

    private static void Check(uint error)
    {
        if (error != 0) throw new System.ComponentModel.Win32Exception((int)error);
    }

    private static Guid ActivePlan()
    {
        Check(NativeMethods.PowerGetActiveScheme(0, out var pointer));
        try { return Marshal.PtrToStructure<Guid>(pointer); }
        finally { NativeMethods.LocalFree(pointer); }
    }

    private static PowerMode? ReadMode()
    {
        try
        {
            if (NativeMethods.PowerGetActualOverlayScheme(out var overlay) != 0) return null;
            foreach (var (mode, id) in Overlays)
                if (id == overlay) return mode;
            return PowerMode.Balanced; // vendor or intermediate overlay
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    private static List<PowerPlan> ReadPlans()
    {
        const uint accessScheme = 16;
        var plans = new List<PowerPlan>();
        for (uint i = 0; ; i++)
        {
            var id = Guid.Empty;
            uint size = 16;
            if (NativeMethods.PowerEnumerate(0, 0, 0, accessScheme, i, ref id, ref size) != 0) return plans;

            uint length = 0;
            NativeMethods.PowerReadFriendlyName(0, ref id, 0, 0, null, ref length);
            var buffer = new byte[length];
            var named = length > 2 && NativeMethods.PowerReadFriendlyName(0, ref id, 0, 0, buffer, ref length) == 0;
            plans.Add(new(id, named ? Encoding.Unicode.GetString(buffer).TrimEnd('\0') : id.ToString()));
        }
    }
}
