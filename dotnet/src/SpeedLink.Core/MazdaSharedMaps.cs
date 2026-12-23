using System.Xml.Linq;

namespace SpeedLink.Core;

/// <summary>Only reviewed Mazda layouts can migrate former map names to a single control.</summary>
internal static class MazdaSharedMaps
{
    private sealed record Pair(int Address, int Length, string First, string Second, string Combined);
    private static Pair[] Thresholds(int delta) =>
    [
        new(0xA718 - delta, 14, "Closed Loop Open Loop APP Threshold 2",
            "Closed Loop Open Loop APP Threshold 4", "Closed Loop Open Loop APP Thresholds 2 and 4"),
        new(0xA590 - delta, 14, "Closed Loop Open Loop APP Threshold 3",
            "Closed Loop Open Loop APP Threshold 5", "Closed Loop Open Loop APP Thresholds 3 and 5"),
        new(0xD418 - delta, 14, "Closed Loop Load Limit 2",
            "Closed Loop Open Loop Load Threshold 3", "Closed Loop Load Limit 2 / Open Loop Load Threshold 3")
    ];

    private static readonly Pair[] Enrichment =
    [
        new(0xD1970, 7, "Enrichment Multiplier - Cold Start and Warmup",
            "Enrichment Multiplier - Supplemental", "Enrichment Multiplier - Cold Start, Warmup and Supplemental"),
        new(0xD11A8, 29, "Supplemental Fuel Enrichment - Load Multiplier 1 - Alternate Mode",
            "Supplemental Fuel Enrichment - Load Multiplier 2", "Supplemental Fuel Enrichment - Load Multipliers 1 (Alternate) and 2")
    ];

    // Normalize older imports in memory. An address match alone cannot establish
    // equivalent scaling, axis values or whether two controls are independent bits.
    internal static Dictionary<XElement, string[]> Consolidate(string identity, XElement[] nodes)
    {
        Pair[] pairs = identity.Length < 9 ? [] : identity[..9] switch
        {
            "L33XEH000" or "L35HEH000" => Thresholds(0),
            "L37JEF000" => Thresholds(4),
            "L3CGEE000" or "L3ECEA000" => Enrichment,
            _ => []
        };
        var aliases = new Dictionary<XElement, string[]>();
        if (pairs.Length == 0) return aliases;
        var lookup = nodes.ToLookup(n => (string?)n.Attribute("name"));
        foreach (var pair in pairs)
        {
            bool Matches(XElement n) =>
                string.Equals((string?)n.Attribute("storageaddress"), $"0x{pair.Address:x}", StringComparison.OrdinalIgnoreCase) &&
                (string?)n.Attribute("type") == "2D" && (string?)n.Attribute("storagetype") == "float" &&
                (string?)n.Attribute("endian") == "big" && (string?)n.Attribute("sizex") == pair.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
                n.Attribute("sizey") is null && !n.Elements("bit").Any() && !n.Elements("state").Any();
            var names = new[] { pair.First, pair.Second };
            if (lookup[pair.Combined].Any())
            {
                var current = lookup[pair.Combined].First();
                if (Matches(current) &&
                    !lookup[pair.First].Any() && !lookup[pair.Second].Any())
                    aliases.Add(current, names);
                continue;
            }
            if (lookup[pair.First].Count() != 1 || lookup[pair.Second].Count() != 1) continue;
            var a = lookup[pair.First].Single();
            var b = lookup[pair.Second].Single();
            if (!Matches(a) || !Matches(b) || !XNode.DeepEquals(Layout(a), Layout(b))) continue;
            a.SetAttributeValue("name", pair.Combined);
            string text = a.Element("description")?.Value ?? "";
            string oldNotice = $"Shares ROM storage with {pair.Second}. Editing either table changes both. ";
            if (text.StartsWith(oldNotice, StringComparison.Ordinal)) text = text[oldNotice.Length..];
            a.SetElementValue("description", $"One edit changes both {pair.First} and {pair.Second}. {text}");
            b.Remove();
            aliases.Add(a, names);
        }
        return aliases;
    }

    private static XElement Layout(XElement source)
    {
        var layout = new XElement(source);
        layout.Attribute("name")?.Remove();
        layout.Attribute("category")?.Remove();
        layout.Elements("description").Remove();
        foreach (var axis in layout.Elements("table"))
        {
            // These two Gen 2 labels differ only in their spelling of the same units.
            string? label = (string?)axis.Attribute("name");
            if (label == "Engine Coolant Temperature (\u00b0F)") axis.SetAttributeValue("name", "Coolant Temperature (degF)");
            if (label == "Load (load)") axis.SetAttributeValue("name", "Load");
        }
        return layout;
    }
}
