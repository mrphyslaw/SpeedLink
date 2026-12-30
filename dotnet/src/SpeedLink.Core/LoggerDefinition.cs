using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SpeedLink.Core;

internal sealed class LoggerInputLimitException(string message) : TransportException(message);

public readonly record struct LoggerSample(double Value, DateTimeOffset Timestamp, bool IsValid = true);
public sealed record LoggerChannel(string Id, string Name, string Group, string Unit, string Help,
    string? Query, IReadOnlyList<string> Inputs, IReadOnlyList<string> DisplayUnits);
public sealed record UnavailableLoggerChannel(string Id, string Name, string Reason);

public sealed class LoggerCurve
{
    public IReadOnlyList<double> Breakpoints { get; }
    public IReadOnlyList<double> Values { get; }

    public LoggerCurve(IReadOnlyList<double> breakpoints, IReadOnlyList<double> values)
    {
        if (breakpoints.Count is < 2 or > 64 || breakpoints.Count != values.Count)
            throw new InvalidDataException("Logger curve needs matching breakpoints and values.");
        for (int i = 0; i < breakpoints.Count; i++)
        {
            if (!double.IsFinite(breakpoints[i]) || !double.IsFinite(values[i]) || (i > 0 && !(breakpoints[i] > breakpoints[i - 1])))
                throw new InvalidDataException("Logger curve breakpoints must increase and stay finite.");
        }
        Breakpoints = breakpoints.ToArray();
        Values = values.ToArray();
    }

    public double At(double position)
    {
        if (!double.IsFinite(position)) throw new InvalidDataException("Non-finite logger value.");
        if (position <= Breakpoints[0]) return Values[0];
        if (position >= Breakpoints[^1]) return Values[^1];
        int upper = 1;
        while (Breakpoints[upper] < position) upper++;
        double span = Breakpoints[upper] - Breakpoints[upper - 1];
        double weight = (position - Breakpoints[upper - 1]) / span;
        return Values[upper - 1] + weight * (Values[upper] - Values[upper - 1]);
    }
}

public sealed class LoggerCalibration
{
    public IReadOnlyDictionary<string, double> Values { get; }
    public IReadOnlyDictionary<string, LoggerCurve> Curves { get; }
    public string? SourceRomSha256 { get; }

    internal LoggerCalibration(IDictionary<string, double> values, string? sourceRomSha256, IDictionary<string, LoggerCurve>? curves = null)
    {
        if (!values.TryGetValue("map_gain_kpa_per_v", out double gain) || !double.IsFinite(gain) || gain <= 0 ||
            !values.TryGetValue("map_offset_kpa", out double offset) || !double.IsFinite(offset))
            throw new InvalidDataException("MAP calibration needs a positive finite gain and a finite offset.");
        Values = new ReadOnlyDictionary<string, double>(new Dictionary<string, double>(values, StringComparer.Ordinal));
        Curves = new ReadOnlyDictionary<string, LoggerCurve>(curves is null
            ? new Dictionary<string, LoggerCurve>(StringComparer.Ordinal)
            : new Dictionary<string, LoggerCurve>(curves, StringComparer.Ordinal));
        SourceRomSha256 = sourceRomSha256;
    }

    public static LoggerCalibration ExplicitMap(double gainKpaPerVolt, double subtractKpa) => new(
        new Dictionary<string, double> { ["map_gain_kpa_per_v"] = gainKpaPerVolt, ["map_offset_kpa"] = subtractKpa }, null);

    public LoggerCalibration WithCurve(string name, IReadOnlyList<double> breakpoints, IReadOnlyList<double> values)
    {
        var curves = new Dictionary<string, LoggerCurve>(Curves, StringComparer.Ordinal)
        {
            [name] = new LoggerCurve(breakpoints, values)
        };
        return new LoggerCalibration(new Dictionary<string, double>(Values, StringComparer.Ordinal), SourceRomSha256, curves);
    }
}

/// <summary>Offline definition reader and decoder. This class performs no adapter or ECU operations.</summary>
public sealed class LoggerDefinition
{
    private static readonly Lazy<IReadOnlyList<LoggerDefinition>> bundled = new(() =>
    {
        var assembly = typeof(LoggerDefinition).Assembly;
        var profiles = new List<LoggerDefinition>();
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("SpeedLink.Core.Logging.", StringComparison.Ordinal) && n.EndsWith(".logger.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var file = assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException("Bundled logger profile is missing.");
            using var memory = new MemoryStream(); file.CopyTo(memory); profiles.Add(Parse(memory.ToArray()));
        }
        if (profiles.Count == 0 || profiles.SelectMany(p => p.SoftwareIds).Distinct(StringComparer.Ordinal).Count() != profiles.Sum(p => p.SoftwareIds.Count))
            throw new InvalidDataException("Logger catalog is empty or has duplicate software IDs.");
        return profiles.AsReadOnly();
    });
    public static IReadOnlyList<LoggerDefinition> Known => bundled.Value;
    public static LoggerDefinition Speed6 => Known.Single(p => p.SoftwareIds.Contains("L38KEH000", StringComparer.Ordinal));
    public static LoggerDefinition? ForCalibration(string? calibration)
    {
        var matches = Known.Where(p => p.MatchesCalibrationId(calibration)).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
    public static (LoggerDefinition Definition, LoggerCalibration Calibration) BindKnownRom(ReadOnlySpan<byte> image, IReadOnlyList<LoggerDefinition>? definitions = null)
    {
        if (image.Length != 1_048_576) throw new InvalidDataException("Load a complete 1 MiB ECU image.");
        LoggerDefinition? match = null;
        foreach (var profile in definitions ?? Known)
        {
            if (!profile.HasSoftwareMarker(image)) continue;
            if (match is not null) throw new InvalidDataException("The image contains multiple logger software identities.");
            match = profile;
        }
        if (match is null) throw new InvalidDataException("No logger profile matches this ROM. ROM reading is still available.");
        return (match, match.BindRom(image));
    }
    internal static bool AllowsKnownReadRequest(ReadOnlySpan<byte> request)
    {
        foreach (var profile in Known) if (profile.AllowsReadRequest(request)) return true;
        return false;
    }
    internal bool AllowsReadRequest(ReadOnlySpan<byte> request) => request.Length == 3 && request[0] == 0x22 && queries.ContainsKey(Convert.ToHexString(request[1..]));
    private readonly JsonElement root;
    private readonly Dictionary<string, JsonElement> queries;
    private readonly Dictionary<string, JsonElement> channels;
    private readonly Dictionary<(string Channel, string Input), double> inputMaxima = new();
    public IReadOnlyCollection<string> ChannelIds => channels.Keys;
    public IReadOnlyCollection<string> QueryIds => queries.Keys;
    public string Id => Text(root, "id");
    public string DefinitionVersion => Text(root, "definitionVersion");
    public string Vehicle => Text(root, "vehicle");
    public IReadOnlyList<UnavailableLoggerChannel> UnavailableChannels => root.TryGetProperty("unavailableChannels", out var unavailable) ?
        unavailable.EnumerateArray().Select(c => new UnavailableLoggerChannel(Text(c, "id"), Text(c, "name"), Text(c, "reason"))).ToArray() : [];
    public IReadOnlyList<string> SoftwareIds => root.GetProperty("softwareIds").EnumerateArray().Select(x => x.GetString()!).ToArray();
    public IReadOnlyList<LoggerChannel> Channels => channels.Values.Select(c => new LoggerChannel(
        Text(c, "id"), Text(c, "name"), Text(c, "group"), Text(c, "unit"), Text(c, "help"),
        Text(c, "kind") == "query" ? Text(c, "query") : null,
        Text(c, "kind") == "calculated" ? c.GetProperty("calculation").GetProperty("inputs").EnumerateArray().Select(x => x.GetString()!).ToArray() : [],
        new[] { Text(c, "unit") }.Concat(CommonUnits(Text(c, "unit"))).Concat(c.TryGetProperty("displayConversions", out var units) ?
            units.EnumerateArray().Select(x => Text(x, "unit")) : []).ToArray())).ToArray();
    private static string[] CommonUnits(string unit) => unit switch { "kPa" => ["psi", "bar"], "degC" => ["degF"], "km/h" => ["mph"], _ => [] };
    public bool MatchesCalibrationId(string? calibration) => calibration is not null && SoftwareIds.Any(id =>
        MatchesIdentityToken(calibration, id) || RomInspector.KnownProfiles.Any(profile =>
            profile.Calibration == id && MatchesIdentityToken(calibration, profile.Identity)));
    private static bool MatchesIdentityToken(string calibration, string identity) =>
        // ECUs can report the complete ROM identity, including its adjacent build ID.
        // Accept only known complete identities; an arbitrary suffix is not a match.
        System.Text.RegularExpressions.Regex.IsMatch(calibration, "(?<![A-Z0-9])" +
            System.Text.RegularExpressions.Regex.Escape(identity) + "(?![A-Z0-9])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private LoggerDefinition(JsonElement element)
    {
        root = element.Clone();
        if (root.GetProperty("schemaVersion").GetInt32() != 1)
            throw new InvalidDataException("Unsupported logger definition version.");
        var protocol = root.GetProperty("protocol");
        if (Text(protocol, "transport") != "ISO15765" || protocol.GetProperty("canBitrate").GetInt32() != 500000 ||
            Text(protocol, "requestCanId") != "0x7E0" || Text(protocol, "responseCanId") != "0x7E8" ||
            Text(protocol, "service") != "0x22" || Text(protocol, "positiveService") != "0x62" ||
            Text(protocol, "byteOrder") != "big" || protocol.GetProperty("identifierBytes").GetInt32() != 2 ||
            !protocol.GetProperty("requireExactResponseLength").GetBoolean() || !protocol.GetProperty("requireIdentifierEcho").GetBoolean() ||
            protocol.GetProperty("sessionChanges").GetArrayLength() != 0 || Text(protocol, "sessionPolicy") != "normal_application_logging")
            throw new InvalidDataException("Logger definitions must use the bounded read-only identifier protocol.");
        queries = root.GetProperty("queries").EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        channels = root.GetProperty("channels").EnumerateArray().ToDictionary(p => Text(p, "id"), p => p, StringComparer.Ordinal);
        if (queries.Count is < 1 or > 128 || channels.Count is < 1 or > 256)
            throw new InvalidDataException("Unexpected logger definition size.");
        if (root.GetProperty("codeFingerprints").GetArrayLength() is < 1 or > 16)
            throw new InvalidDataException("Logger definitions need ROM code fingerprints.");
        foreach (var fingerprint in root.GetProperty("codeFingerprints").EnumerateArray())
        {
            string hash = Text(fingerprint, "sha256");
            if (hash.Length != 64 || hash.Any(c => !"0123456789abcdefABCDEF".Contains(c)) ||
                fingerprint.GetProperty("ranges").GetArrayLength() is < 1 or > 16)
                throw new InvalidDataException("Invalid logger code fingerprint.");
            foreach (var range in fingerprint.GetProperty("ranges").EnumerateArray())
            {
                int start = Hex(Text(range, "start")), length = range.GetProperty("length").GetInt32();
                if (length < 1 || start < 0 || start > 1_048_576 - length)
                    throw new InvalidDataException("Invalid logger code range.");
            }
        }
        foreach (var (id, query) in queries)
        {
            if (id.Length != 4 || id.Any(c => !"0123456789ABCDEF".Contains(c)) ||
                Text(query, "requestHex") != "22" + id || Text(query, "positiveHeaderHex") != "62" + id ||
                query.GetProperty("dataBytes").GetInt32() is not (1 or 2 or 4))
                throw new InvalidDataException("Invalid logger query.");
        }
        foreach (var (channelId, channel) in channels)
        {
            if (Text(channel, "kind") == "query")
            {
                if (!queries.TryGetValue(Text(channel, "query"), out var query))
                    throw new InvalidDataException("Unknown logger query dependency.");
                var decode = channel.GetProperty("decode");
                int start = decode.GetProperty("byteOffset").GetInt32(), width = decode.GetProperty("byteLength").GetInt32();
                if (width is not (1 or 2 or 4) || start < 0 || start > query.GetProperty("dataBytes").GetInt32() - width)
                    throw new InvalidDataException("Logger field exceeds its payload.");
                if (Text(decode, "operation") == "bit")
                {
                    ulong mask = decode.GetProperty("mask").GetUInt64();
                    if (mask == 0 || (mask & (mask - 1)) != 0 || mask >= (1UL << (8 * width)) || decode.GetProperty("signed").GetBoolean())
                        throw new InvalidDataException("Invalid logger bit mask.");
                }
                else if (Text(decode, "operation") == "linear")
                {
                    Number(decode, "multiplier"); Number(decode, "offset");
                    if (decode.TryGetProperty("afterLinear", out var transform) &&
                        (Text(transform, "operation") != "calibrated_affine" || Text(transform, "gain") != "map_gain_kpa_per_v" ||
                         Text(transform, "subtract") != "map_offset_kpa"))
                        throw new InvalidDataException("Unsupported calibration operation.");
                }
                else throw new InvalidDataException("Unsupported logger decode operation.");
            }
            else if (Text(channel, "kind") == "calculated")
            {
                var calculation = channel.GetProperty("calculation");
                string operation = Text(calculation, "operation");
                int inputs = calculation.GetProperty("inputs").GetArrayLength();
                bool paired = operation is "subtract" or "ratio_percent" or "crank_angle_duration" ||
                    (operation == "product_divide" && Number(calculation, "divisor") > 0);
                bool wrongWidth = operation is "calibrated_curve" or "mass_to_pulse_ms" ? inputs != 1 : (!paired || inputs != 2);
                if (wrongWidth || !calculation.GetProperty("requireValidFreshInputs").GetBoolean())
                    throw new InvalidDataException("Invalid calculated logger inputs.");
                if (operation == "calibrated_curve")
                {
                    var binding = root.GetProperty("calibration").GetProperty("bindings").GetProperty(Text(calculation, "curve"));
                    if (Text(binding, "operation") != "uint16_difference")
                        throw new InvalidDataException("Calculated curve is not a calibration difference.");
                }
                else if (operation == "mass_to_pulse_ms")
                {
                    var bindings = root.GetProperty("calibration").GetProperty("bindings");
                    if (channelId != "injection_pulsewidth" || Text(channel, "unit") != "ms" ||
                        calculation.GetProperty("inputs")[0].GetString() != "fuel_injection_amount" ||
                        !channels.TryGetValue("fuel_injection_amount", out var mass) || Text(mass, "unit") != "mg" ||
                        !bindings.TryGetProperty("injector_quantity_scale", out _) || !bindings.TryGetProperty("fuel_specific_gravity", out _))
                        throw new InvalidDataException("Pulse estimation needs fuel mass in mg and both injector calibration bindings.");
                }
                else if (operation is not ("subtract" or "product_divide" or "ratio_percent" or "crank_angle_duration"))
                    throw new InvalidDataException("Unsupported logger calculation.");
                if (calculation.TryGetProperty("inputLimits", out var limits))
                {
                    var dependencies = calculation.GetProperty("inputs").EnumerateArray().Select(input => input.GetString()).ToArray();
                    if (limits.ValueKind != JsonValueKind.Object || limits.EnumerateObject().Count() is < 1 or > 2)
                        throw new InvalidDataException("Invalid calculated logger input limits.");
                    foreach (var limit in limits.EnumerateObject())
                    {
                        if (!dependencies.Contains(limit.Name) || limit.Value.ValueKind != JsonValueKind.Object ||
                            limit.Value.EnumerateObject().Count() != 1 || !limit.Value.TryGetProperty("exclusiveMaximum", out var maximum) ||
                            maximum.ValueKind != JsonValueKind.Number)
                            throw new InvalidDataException("Invalid calculated logger input limit.");
                        inputMaxima.Add((channelId, limit.Name), Number(limit.Value, "exclusiveMaximum"));
                    }
                }
            }
            else throw new InvalidDataException("Unsupported logger channel kind.");
        }
        // Older imported Gen 2 profiles predate inputLimits. Preserve the F40B wire ceiling.
        if (channels.TryGetValue("manifold_absolute_pressure", out var map) && Text(map, "kind") == "query" &&
            Text(map, "query") == "F40B" && Text(map, "unit") == "kPa" && queries["F40B"].GetProperty("dataBytes").GetInt32() == 1)
        {
            var key = ("boost_pressure", "manifold_absolute_pressure");
            inputMaxima[key] = Math.Min(255, inputMaxima.GetValueOrDefault(key, 255));
        }
        foreach (var binding in root.GetProperty("calibration").GetProperty("bindings").EnumerateObject())
            if (Text(binding.Value, "operation") == "uint16_difference") ValidateWindowBinding(binding.Value);
        var complete = new HashSet<string>(StringComparer.Ordinal);
        void Visit(string id, HashSet<string> active)
        {
            if (complete.Contains(id)) return;
            if (!channels.TryGetValue(id, out var channel) || !active.Add(id))
                throw new InvalidDataException("Unknown or circular logger dependency.");
            if (Text(channel, "kind") == "calculated")
                foreach (var input in channel.GetProperty("calculation").GetProperty("inputs").EnumerateArray())
                    Visit(input.GetString()!, active);
            active.Remove(id); complete.Add(id);
        }
        foreach (string id in channels.Keys) Visit(id, new HashSet<string>(StringComparer.Ordinal));
    }

    public static LoggerDefinition Load(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 2 or > 1_048_576) throw new InvalidDataException("Unexpected logger definition size.");
        byte[] data = new byte[(int)file.Length];
        file.ReadExactly(data);
        if (file.ReadByte() != -1) throw new InvalidDataException("Logger definition changed while reading.");
        return Parse(data);
    }

    public static LoggerDefinition Parse(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.Length is < 2 or > 1_048_576) throw new InvalidDataException("Unexpected logger definition size.");
        using var document = JsonDocument.Parse(utf8Json.ToArray(), new JsonDocumentOptions { MaxDepth = 48 });
        void Unique(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Object)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in node.EnumerateObject())
                {
                    if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate logger definition property.");
                    Unique(property.Value);
                }
            }
            else if (node.ValueKind == JsonValueKind.Array)
                foreach (var item in node.EnumerateArray()) Unique(item);
        }
        Unique(document.RootElement);
        return new LoggerDefinition(document.RootElement);
    }

    public byte[] RequestFor(string channelId)
    {
        var channel = channels[channelId];
        if (Text(channel, "kind") != "query") throw new InvalidOperationException("Calculated channels have no ECU request.");
        return Convert.FromHexString(Text(queries[Text(channel, "query")], "requestHex"));
    }

    public int ResponseLengthFor(string channelId)
    {
        var channel = channels[channelId];
        if (Text(channel, "kind") != "query") throw new InvalidOperationException("Calculated channels have no ECU reply.");
        return 3 + queries[Text(channel, "query")].GetProperty("dataBytes").GetInt32();
    }

    public double Decode(string channelId, ReadOnlySpan<byte> response, LoggerCalibration? calibration = null)
    {
        var channel = channels[channelId];
        if (Text(channel, "kind") != "query") throw new InvalidOperationException("Use Calculate for calculated channels.");
        var query = queries[Text(channel, "query")];
        if (response.Length == 3 && response[0] == 0x7F && response[1] == 0x22)
            throw new NegativeResponseException(0x22, response[2]);
        byte[] header = Convert.FromHexString(Text(query, "positiveHeaderHex"));
        if (response.Length != 3 + query.GetProperty("dataBytes").GetInt32() || !response[..3].SequenceEqual(header))
            throw new TransportException("Unexpected logger response length or identifier.");
        var decode = channel.GetProperty("decode");
        int width = decode.GetProperty("byteLength").GetInt32(), start = 3 + decode.GetProperty("byteOffset").GetInt32();
        ulong raw = 0;
        foreach (byte value in response.Slice(start, width)) raw = (raw << 8) | value;
        if (Text(decode, "operation") == "bit") return (raw & decode.GetProperty("mask").GetUInt64()) != 0 ? 1 : 0;
        long signed = (long)raw;
        if (decode.GetProperty("signed").GetBoolean() && (raw & (1UL << (width * 8 - 1))) != 0) signed -= 1L << (width * 8);
        double result = signed * Number(decode, "multiplier") + Number(decode, "offset");
        if (decode.TryGetProperty("afterLinear", out var transform))
        {
            if (calibration is null) throw new InvalidOperationException("Load a matching ECU backup or explicitly select the MAP calibration.");
            result = result * calibration.Values[Text(transform, "gain")] - calibration.Values[Text(transform, "subtract")];
        }
        return Finite(result);
    }

    public double Calculate(string channelId, IReadOnlyDictionary<string, LoggerSample> inputs, DateTimeOffset now,
        TimeSpan maxAge, TimeSpan maxSkew, LoggerCalibration? calibration = null)
    {
        if (maxAge <= TimeSpan.Zero || maxSkew < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maxAge));
        var channel = channels[channelId];
        if (Text(channel, "kind") != "calculated") throw new InvalidOperationException("This channel is queried directly.");
        var calculation = channel.GetProperty("calculation");
        var values = new List<LoggerSample>(2);
        foreach (var input in calculation.GetProperty("inputs").EnumerateArray())
        {
            string inputId = input.GetString()!;
            if (!inputs.TryGetValue(inputId, out var sample) || !sample.IsValid || !double.IsFinite(sample.Value) ||
                sample.Timestamp > now || now - sample.Timestamp > maxAge)
                throw new TransportException("Calculated logger input is missing, invalid or stale.");
            if (inputMaxima.TryGetValue((channelId, inputId), out var maximum) && sample.Value >= maximum)
                throw new LoggerInputLimitException(inputId == "manifold_absolute_pressure" && maximum == 255
                    ? "MAP saturated at 255 kPa" : "Calculated input reached its profile limit");
            values.Add(sample);
        }
        if (values.Count == 2 && (values[0].Timestamp - values[1].Timestamp).Duration() > maxSkew)
            throw new TransportException("Calculated logger inputs are too far apart in time.");
        string operation = Text(calculation, "operation");
        if (operation == "subtract") return Finite(values[0].Value - values[1].Value);
        if (operation == "mass_to_pulse_ms")
        {
            if (values[0].Value < 0 || calibration is null ||
                !calibration.Values.TryGetValue("injector_quantity_scale", out double scale) || !double.IsFinite(scale) || scale <= 0 ||
                !calibration.Values.TryGetValue("fuel_specific_gravity", out double gravity) || !double.IsFinite(gravity) || gravity <= 0)
                throw new TransportException("Pulse estimation needs valid fuel mass and a matching ROM calibration.");
            // The ECU uses grams * raw quantity scale * 0.5 / specific gravity. The logged mass is in mg.
            return Finite(values[0].Value * scale / (2000 * gravity));
        }
        if (operation == "product_divide") return Finite(values[0].Value * values[1].Value / Number(calculation, "divisor"));
        if (operation == "ratio_percent")
        {
            if (values[0].Value < 0 || values[1].Value <= 0)
                throw new TransportException("Calculated logger input is missing, invalid or stale.");
            return Finite(100 * values[0].Value / values[1].Value);
        }
        if (operation == "crank_angle_duration")
        {
            // Milliseconds for a crank span: degrees * 1000 / (rpm * 6). A full revolution is 360 degrees and 60/rpm seconds.
            if (values[0].Value <= 0 || values[1].Value <= 0)
                throw new TransportException("Calculated logger input is missing, invalid or stale.");
            return Finite(values[0].Value * 1000 / (values[1].Value * 6));
        }
        if (calibration is null || !calibration.Curves.TryGetValue(Text(calculation, "curve"), out var curve) || values[0].Value < 0)
            throw new TransportException("Calculated logger input is missing, invalid or stale.");
        double window = curve.At(values[0].Value);
        if (window <= 0) throw new TransportException("Calculated logger input is missing, invalid or stale.");
        return Finite(window);
    }

    public double ConvertDisplay(string channelId, double canonicalValue, string unit, IReadOnlyDictionary<string, double>? parameters = null)
    {
        var channel = channels[channelId];
        if (Text(channel, "unit") == unit) return Finite(canonicalValue);
        string canonicalUnit = Text(channel, "unit");
        if (canonicalUnit == "kPa" && unit == "psi") return Finite(canonicalValue / 6.894757293168);
        if (canonicalUnit == "kPa" && unit == "bar") return Finite(canonicalValue / 100);
        if (canonicalUnit == "degC" && unit == "degF") return Finite(canonicalValue * 1.8 + 32);
        if (canonicalUnit == "km/h" && unit == "mph") return Finite(canonicalValue / 1.609344);
        if (channel.TryGetProperty("displayConversions", out var conversions))
            foreach (var conversion in conversions.EnumerateArray())
                if (Text(conversion, "unit") == unit)
                {
                    if (Text(conversion, "operation") == "linear")
                        return Finite(canonicalValue * Number(conversion, "multiplier") + Number(conversion, "offset"));
                    if (Text(conversion, "operation") == "multiply_parameter" && parameters is not null &&
                        parameters.TryGetValue(Text(conversion, "parameter"), out double multiplier) && double.IsFinite(multiplier) && multiplier > 0)
                        return Finite(canonicalValue * multiplier);
                    throw new InvalidOperationException("This display requires an explicit valid conversion parameter.");
                }
        throw new InvalidOperationException("Unsupported logger display unit.");
    }

    private bool HasSoftwareMarker(ReadOnlySpan<byte> image)
    {
        // Gen2 has an address-bound complete identity, not a Gen1 SW filename marker.
        foreach (var profile in RomInspector.KnownProfiles.Where(p => p.Family == "Gen2" && SoftwareIds.Contains(p.Calibration)))
            if (image.Length >= profile.IdentityOffset + profile.Identity.Length &&
                image.Slice(profile.IdentityOffset, profile.Identity.Length).SequenceEqual(Encoding.ASCII.GetBytes(profile.Identity))) return true;
        foreach (string id in SoftwareIds)
        {
            if (RomInspector.KnownProfiles.Any(p => p.Family == "Gen2" && p.Calibration == id)) continue;
            if (image.IndexOf(Encoding.ASCII.GetBytes("SW-" + id + ".HEX")) >= 0) return true;
        }
        return false;
    }
    public LoggerCalibration BindRom(ReadOnlySpan<byte> image)
    {
        if (image.Length != 1_048_576) throw new InvalidDataException("Logger calibration requires a complete 1 MiB image.");
        if (!HasSoftwareMarker(image)) throw new InvalidDataException("Logger software ID does not match the ROM.");
        foreach (var fingerprint in root.GetProperty("codeFingerprints").EnumerateArray())
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var range in fingerprint.GetProperty("ranges").EnumerateArray())
            {
                int start = Hex(Text(range, "start")), length = range.GetProperty("length").GetInt32();
                if (length < 1 || start < 0 || start > image.Length - length) throw new InvalidDataException("Invalid logger code range.");
                hash.AppendData(image.Slice(start, length));
            }
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(Text(fingerprint, "sha256"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The ROM logger code differs from this definition.");
        }
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        var curves = new Dictionary<string, LoggerCurve>(StringComparer.Ordinal);
        foreach (var binding in root.GetProperty("calibration").GetProperty("bindings").EnumerateObject())
        {
            string operation = Text(binding.Value, "operation");
            if (operation == "uint16_difference")
            {
                curves.Add(binding.Name, ReadWindow(image, binding.Value));
                continue;
            }
            var sources = binding.Value.GetProperty("sources");
            if (sources.GetArrayLength() is < 1 or > 8 || (operation != "product" && (operation != "read" || sources.GetArrayLength() != 1)))
                throw new InvalidDataException("Unsupported logger calibration binding.");
            double result = 1;
            foreach (var source in sources.EnumerateArray())
            {
                int offset = Hex(Text(source, "offset"));
                bool quantityScale = binding.Name == "injector_quantity_scale";
                if (Text(source, "storage") != (quantityScale ? "uint8" : "float32") || Text(source, "byteOrder") != "big" ||
                    offset < 0 || offset > image.Length - (quantityScale ? 1 : 4))
                    throw new InvalidDataException("Unsupported logger calibration storage.");
                double value = quantityScale ? image[offset] : BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(image.Slice(offset, 4)));
                if ((quantityScale || binding.Name == "fuel_specific_gravity") && (!double.IsFinite(value) || value <= 0))
                    throw new InvalidDataException("Injector quantity scale and fuel specific gravity must be positive and finite.");
                result *= Finite(value);
            }
            values.Add(binding.Name, Finite(result));
        }
        return new LoggerCalibration(values, Convert.ToHexString(SHA256.HashData(image)).ToLowerInvariant(), curves);
    }

    private void ValidateWindowBinding(JsonElement binding)
    {
        double scale = Number(binding, "scale");
        if (scale <= 0) throw new InvalidDataException("Injection window scale must be positive.");
        var breakpoints = binding.GetProperty("breakpoints").EnumerateArray().Select(item => item.GetDouble()).ToArray();
        var start = binding.GetProperty("startPhaseMaximum");
        var end = binding.GetProperty("capacityEndPhaseMinimum");
        int count = start.GetProperty("count").GetInt32();
        if (count != end.GetProperty("count").GetInt32() || count != breakpoints.Length)
            throw new InvalidDataException("Injection window tables must share one RPM axis.");
        _ = new LoggerCurve(breakpoints, new double[count]);
        int startOffset = TableOffset(start, count), endOffset = TableOffset(end, count);
        if (startOffset < endOffset + count * 2 && endOffset < startOffset + count * 2)
            throw new InvalidDataException("Injection window tables overlap.");
        foreach (var fingerprint in root.GetProperty("codeFingerprints").EnumerateArray())
            foreach (var range in fingerprint.GetProperty("ranges").EnumerateArray())
            {
                int rangeStart = Hex(Text(range, "start")), length = range.GetProperty("length").GetInt32();
                if (startOffset < rangeStart + length && startOffset + count * 2 > rangeStart ||
                    endOffset < rangeStart + length && endOffset + count * 2 > rangeStart)
                    throw new InvalidDataException("Injection window tables must stay outside logger code fingerprints.");
            }
    }

    private static int TableOffset(JsonElement source, int count)
    {
        int offset = Hex(Text(source, "offset"));
        if (Text(source, "storage") != "uint16" || Text(source, "byteOrder") != "big" || count != source.GetProperty("count").GetInt32() ||
            offset < 0 || offset > 1_048_576 - count * 2)
            throw new InvalidDataException("Unsupported injection window storage.");
        return offset;
    }

    private static LoggerCurve ReadWindow(ReadOnlySpan<byte> image, JsonElement binding)
    {
        double scale = Number(binding, "scale");
        var breakpoints = binding.GetProperty("breakpoints").EnumerateArray().Select(item => item.GetDouble()).ToArray();
        int count = breakpoints.Length;
        int start = TableOffset(binding.GetProperty("startPhaseMaximum"), count);
        int end = TableOffset(binding.GetProperty("capacityEndPhaseMinimum"), count);
        var degrees = new double[count];
        for (int i = 0; i < count; i++)
        {
            int earliest = BinaryPrimitives.ReadUInt16BigEndian(image.Slice(start + i * 2, 2));
            int latest = BinaryPrimitives.ReadUInt16BigEndian(image.Slice(end + i * 2, 2));
            degrees[i] = (earliest - latest) * scale;
        }
        return new LoggerCurve(breakpoints, degrees);
    }

    private static string Text(JsonElement node, string name) => node.GetProperty(name).GetString() ?? throw new InvalidDataException("Missing logger text.");
    private static int Hex(string value) => value.StartsWith("0x", StringComparison.Ordinal) ?
        int.Parse(value.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture) : throw new InvalidDataException("Expected hexadecimal logger address.");
    private static double Number(JsonElement node, string name) => Finite(node.GetProperty(name).GetDouble());
    private static double Finite(double value) => double.IsFinite(value) ? value : throw new InvalidDataException("Non-finite logger value.");
}
