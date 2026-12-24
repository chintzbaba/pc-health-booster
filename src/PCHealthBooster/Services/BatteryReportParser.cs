using System.Xml;
using System.Xml.Linq;

namespace PCHealthBooster.Services;

/// <summary>
/// Pure parsing of `powercfg /batteryreport /xml` output. Element names are matched
/// loosely because the schema has drifted slightly across Windows builds.
/// </summary>
internal static class BatteryReportParser
{
    public static (int? Design, int? FullCharge) ParseCapacities(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return (null, null);

        try
        {
            var doc = XDocument.Parse(xml);
            // Some laptops have two batteries; report their combined capacity.
            var batteries = doc.Descendants().Where(e => e.Name.LocalName == "Battery")
                .Select(b => (Design: ReadInt(b, "DesignCapacity"), Full: ReadInt(b, "FullChargeCapacity")))
                .Where(b => b.Design > 0 && b.Full is not null).ToList();
            if (batteries.Count > 0) return (batteries.Sum(b => b.Design), batteries.Sum(b => b.Full));

            var design = ReadInt(doc.Root, "DesignCapacity") ?? ReadInt(doc.Root, "Design_Capacity");
            var full = ReadInt(doc.Root, "FullChargeCapacity") ?? ReadInt(doc.Root, "Full_Charge_Capacity");
            return (design, full);
        }
        catch (XmlException)
        {
            return (null, null);
        }
    }

    /// <summary>(full / design) * 100, rounded and clamped to 0-100. Null if either input is unusable.</summary>
    public static int? ComputeHealthPercent(int? design, int? fullCharge)
    {
        if (design is not > 0 || fullCharge is null) return null;
        return (int)Math.Clamp(Math.Round(100.0 * fullCharge.Value / design.Value), 0, 100);
    }

    private static int? ReadInt(XElement? root, string nameFragment)
    {
        var element = root?.Descendants()
            .FirstOrDefault(e => e.Name.LocalName.Contains(nameFragment, StringComparison.OrdinalIgnoreCase));
        return element is not null && int.TryParse(element.Value, out var value) ? value : null;
    }
}
