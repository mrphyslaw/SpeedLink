using System.IO;
using System.Text.Json;

namespace SpeedLink.Desktop;

internal sealed record TraceChoice(string Color, string? Group);

/// <summary>Display choices shared by Live and Recordings, keyed by stable channel ID.</summary>
internal static class TraceChoiceStore
{
    internal const int MaximumGroup = 128;
    private static readonly object gate = new();

    internal static Dictionary<string, TraceChoice> Load(string path)
    {
        lock (gate) return Read(path);
    }

    private static Dictionary<string, TraceChoice> Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return new(StringComparer.Ordinal);
            var saved = JsonSerializer.Deserialize<Dictionary<string, TraceChoice>>(File.ReadAllText(path));
            return saved?.Where(pair => pair.Key.Length is > 0 and <= 80 && pair.Value is not null
                && TracePalette.TryNormalize(pair.Value.Color, out _)
                && (pair.Value.Group is null || ValidGroup(pair.Value.Group)))
                .ToDictionary(pair => pair.Key,
                    pair => new TraceChoice(TracePalette.TryNormalize(pair.Value.Color, out var color) ? color : "", pair.Value.Group),
                    StringComparer.Ordinal) ?? new(StringComparer.Ordinal);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { return new(StringComparer.Ordinal); }
    }

    internal static bool ValidGroup(string value) =>
        int.TryParse(value, out int group) && group >= 1 && group <= MaximumGroup
        && value == group.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static bool Save(string path, Dictionary<string, TraceChoice> choices)
    {
        lock (gate)
        {
            string target = Path.GetFullPath(path);
            string pending = target + ".pending-" + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(output, choices);
                    output.Flush(true);
                }
                File.Move(pending, target, true);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { return false; }
            finally
            {
                try { if (File.Exists(pending)) File.Delete(pending); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    internal static bool UpdateColor(string path, string id, string color)
    {
        if (id.Length is < 1 or > 80 || !TracePalette.TryNormalize(color, out var normalized)) return false;
        lock (gate)
        {
            var choices = Read(path);
            choices[id] = new(normalized, choices.GetValueOrDefault(id)?.Group);
            return Save(path, choices);
        }
    }

    internal static bool UpdateGroup(string path, string id, string group, string fallbackColor)
    {
        if (id.Length is < 1 or > 80 || !ValidGroup(group) || !TracePalette.TryNormalize(fallbackColor, out var normalized)) return false;
        lock (gate)
        {
            var choices = Read(path);
            choices[id] = new(choices.GetValueOrDefault(id)?.Color ?? normalized, group);
            return Save(path, choices);
        }
    }
}
