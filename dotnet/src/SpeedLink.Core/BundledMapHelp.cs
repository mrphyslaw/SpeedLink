using System.Text.Json;
using System.Xml.Linq;

namespace SpeedLink.Core;

// Keep the original XML available for verification. Only the bundled editor view
// gets SpeedLink's extra explanations and labels. Never override a user's import.
internal static class BundledMapHelp
{
    private sealed record Help(string? Units, string? Description);
    private sealed record Group(string[] Calibrations, Dictionary<string, Help> Maps);
    private static readonly Dictionary<(string Calibration, string Name), Help> ByMap = Load();

    private static Dictionary<(string, string), Help> Load()
    {
        using var stream = typeof(BundledMapHelp).Assembly.GetManifestResourceStream("SpeedLink.Core.DisplayHelp.json")
            ?? throw new InvalidDataException("Bundled map help is missing.");
        var groups = JsonSerializer.Deserialize<Group[]>(stream) ?? throw new InvalidDataException("Invalid map help.");
        var result = new Dictionary<(string, string), Help>();
        foreach (var group in groups)
            foreach (string calibration in group.Calibrations)
                foreach (var pair in group.Maps)
                    result.Add((calibration, pair.Key), pair.Value);
        return result;
    }

    internal static void Apply(string calibration, XElement[] tables)
    {
        foreach (var table in tables)
        {
            string name = (string)table.Attribute("name")!;
            if (ByMap.TryGetValue((calibration, name), out var help))
            {
                if (help.Units is not null) table.Element("scaling")!.SetAttributeValue("units", help.Units);
                if (help.Description is not null) table.SetElementValue("description", help.Description);
            }
            if ((string?)table.Attribute("category") == "DTC Controls" && (string?)table.Attribute("type") == "BitwiseSwitch")
            {
                table.Element("scaling")!.SetAttributeValue("units", "enabled / disabled");
                table.Element("description")!.Value +=
                    "\n\nEnabled (1) sets the named bit. Disabled (0) clears it. Changing reporting does not erase stored codes or complete readiness monitors.";
            }
            if (name == "BCS Correction Mode")
                foreach (var state in table.Elements("state"))
                    state.SetAttributeValue("name", (string?)state.Attribute("data") switch
                    {
                        "00" => "Engine load", "01" => "Boost pressure",
                        _ => throw new InvalidDataException("Unexpected BCS correction mode.")
                    });
        }
    }
}
