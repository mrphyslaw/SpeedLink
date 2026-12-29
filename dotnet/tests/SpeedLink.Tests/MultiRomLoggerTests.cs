using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SpeedLink.Core;

namespace SpeedLink.Tests;

public class MultiRomLoggerTests
{
    public static TheoryData<string, int, int, int> Profiles => new()
    {
        { "L38KEH000", 40, 34, 300 }, { "L38KEG000", 40, 34, 300 }, { "L39SED000", 40, 34, 300 },
        { "L39SEE000", 40, 34, 300 }, { "L39SEF000", 40, 34, 300 },
        { "L3M7EF000", 38, 31, 286 }, { "L3M7EH000", 38, 31, 286 }, { "L35HEH000", 38, 32, 286 }, { "L37JEF000", 38, 32, 286 },
        { "L33XEH000", 37, 31, 279 }, { "L3P4EM000", 38, 31, 286 }, { "L3CGEE000", 24, 20, 84 },
        { "L3ECEA000", 26, 22, 92 },
        { "L3M6EG000", 36, 30, 256 }
    };
    private static string Data(string id, string kind) => Path.Combine(AppContext.BaseDirectory, "LoggerDefinitions", $"{id}.{kind}.json");
    private static JsonDocument Vectors(string id) => JsonDocument.Parse(File.ReadAllBytes(Data(id, "vectors")));
    private static LoggerCalibration Calibration(JsonElement root) => LoggerCalibration.ExplicitMap(
        root.GetProperty("calibration").GetProperty("map_gain_kpa_per_v").GetDouble(),
        root.GetProperty("calibration").GetProperty("map_offset_kpa").GetDouble());

    [Theory, MemberData(nameof(Profiles))]
    public void CompleteEcuIdentitySelectsOnlyItsKnownLogger(string id, int channels, int queries, int vectors)
    {
        var definition = LoggerDefinition.ForCalibration(id)!;
        string complete = RomInspector.KnownProfiles.Single(p => p.Calibration == id).Identity;
        foreach (string reported in new[] { id, complete, "SW-" + id + ".HEX", "SW-" + complete + ".HEX" })
        {
            Assert.True(definition.MatchesCalibrationId(reported));
            Assert.Same(definition, LoggerDefinition.ForCalibration(reported));
        }
        foreach (string invalid in new[] { id + "1", id + "L3T9999", complete[..^1], complete + "1", "X" + complete,
            complete[..^1] + (complete[^1] == '0' ? "1" : "0") })
        {
            Assert.False(definition.MatchesCalibrationId(invalid));
            Assert.Null(LoggerDefinition.ForCalibration(invalid));
        }
        string other = RomInspector.KnownProfiles.First(p => p.Calibration != id).Identity;
        Assert.False(definition.MatchesCalibrationId(other));
        Assert.Null(LoggerDefinition.ForCalibration(complete + " " + other));
        using var data = Vectors(id); using var peer = new Peer(definition, data.RootElement);
        var logger = new LiveLogger(definition, Calibration(data.RootElement), peer,
            new EcuIdentity("test", "fixture", null, complete), definition.ChannelIds);
        var frame = logger.ReadFrame();
        Assert.Equal(channels, frame.Readings.Count); Assert.Equal(queries, logger.UngroupedQueryCount); Assert.Equal(id is "L3CGEE000" or "L3ECEA000" ? queries : queries - 4, peer.Requests.Count);
        Assert.Equal(vectors, data.RootElement.GetProperty("vectors").GetArrayLength());
        Assert.All(frame.Readings.Values, reading => AssertCalculatedWindowOrOk(id, reading));
    }

    [Fact]
    public void CatalogCoversExactlyEveryBundledReaderDefinition()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "LoggerDefinitions", "Catalog.json")));
        var expected = Profiles.Select(row => (string)row[0]).Order().ToArray();
        Assert.Equal(expected, LoggerDefinition.Known.SelectMany(p => p.SoftwareIds).Order().ToArray());
        Assert.All(expected, id => Assert.Contains(RomInspector.KnownProfiles, p => p.Calibration == id));
        Assert.Equal(RomInspector.KnownProfiles.Select(p => p.Calibration).Order(), expected);
        Assert.Equal(3641, Profiles.Sum(row => (int)row[3]));
        Assert.Equal(513, LoggerDefinition.Known.Sum(p => p.ChannelIds.Count));
        Assert.Equal(55, LoggerDefinition.Known.Sum(p => p.UnavailableChannels.Count));
        foreach (var profile in document.RootElement.GetProperty("profiles").EnumerateArray())
        {
            string path = Path.Combine(AppContext.BaseDirectory, "LoggerDefinitions", profile.GetProperty("profileFile").GetString()!);
            Assert.Equal(profile.GetProperty("definitionSha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
        }
    }

    [Theory, MemberData(nameof(Profiles))]
    public void NativeVectorsDecodeAndEveryChannelRetainsPendingEcuValidation(string id, int channels, int queries, int vectors)
    {
        var profile = LoggerDefinition.ForCalibration(id)!;
        Assert.NotNull(profile); Assert.Equal(channels, profile.ChannelIds.Count); Assert.Equal(queries, profile.QueryIds.Count);
        using var data = Vectors(id); var calibration = Calibration(data.RootElement);
        var now = DateTimeOffset.UnixEpoch.AddSeconds(1); var covered = new HashSet<string>(); int count = 0;
        foreach (var vector in data.RootElement.GetProperty("vectors").EnumerateArray())
        {
            string channel = vector.GetProperty("channel").GetString()!;
            double actual = vector.GetProperty("type").GetString() == "decode"
                ? profile.Decode(channel, Convert.FromHexString(vector.GetProperty("responseHex").GetString()!), calibration)
                : profile.Calculate(channel, vector.GetProperty("inputs").EnumerateObject().ToDictionary(p => p.Name,
                    p => new LoggerSample(p.Value.GetDouble(), now)), now, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(50), VectorCalibration(vector, calibration));
            double expected = vector.GetProperty("expected").GetDouble();
            Assert.InRange(Math.Abs(actual - expected), 0, Math.Max(1e-10, Math.Abs(expected) * 2e-12));
            covered.Add(channel); count++;
        }
        Assert.Equal(vectors, count); Assert.True(covered.SetEquals(profile.ChannelIds));
        using var definition = JsonDocument.Parse(File.ReadAllBytes(Data(id, "logger")));
        foreach (var channel in definition.RootElement.GetProperty("channels").EnumerateArray())
            Assert.Equal("pending", channel.GetProperty("verification").GetProperty("ecu").GetString());
        Assert.False(definition.RootElement.GetProperty("validation").GetProperty("realEcuTested").GetBoolean());
        Assert.False(definition.RootElement.GetProperty("validation").GetProperty("loggerAdapterBenchTested").GetBoolean());
    }

    [Theory]
    [InlineData("L3CGEE000")]
    [InlineData("L3ECEA000")]
    public void Gen2MapSaturationLeavesAGapOnlyInBoostAndPreservesTheReasonOnReplay(string id)
    {
        const string map = "manifold_absolute_pressure", baro = "barometric_pressure", boost = "boost_pressure";
        var profile = LoggerDefinition.ForCalibration(id)!;
        using var data = Vectors(id);
        var calibration = Calibration(data.RootElement);
        using var peer = new Peer(profile, data.RootElement);
        var identity = new EcuIdentity("test", "fixture", null, id);
        string[] selection = [boost, map, baro];
        var logger = new LiveLogger(profile, calibration, peer, identity, selection);
        using var folder = new TempFolder();
        using var file = new LoggerRecording(folder.Path, profile, calibration, identity, selection,
            selection.ToDictionary(key => key, _ => "kPa"), null, "test", 0);

        foreach (byte pressure in new byte[] { 254, 255, 40 })
        {
            peer.SetPressure(pressure, 100);
            var frame = logger.ReadFrame();
            Assert.Equal((double)pressure, frame.Readings[map].Value);
            Assert.Equal("OK", frame.Readings[map].Status);
            Assert.Equal(100d, frame.Readings[baro].Value);
            var reading = frame.Readings[boost];
            if (pressure == 255)
            {
                Assert.Null(reading.Value);
                Assert.Null(reading.Timestamp);
                Assert.Equal("MAP saturated at 255 kPa", reading.Status);
            }
            else Assert.Equal(pressure - 100d, reading.Value);
            file.Append(frame);
        }
        file.Complete("Complete");
        var replay = RecordedLog.Load(Path.Combine(file.Folder, "log.csv"));
        Assert.Equal(255d, replay.Channels.Single(c => c.Id == map).Samples[1].Value);
        var samples = replay.Channels.Single(c => c.Id == boost).Samples;
        Assert.Equal(154d, samples[0].Value);
        Assert.Null(samples[1].Value);
        Assert.Null(samples[1].SampleSeconds);
        Assert.Equal("MAP saturated at 255 kPa", samples[1].Status);
        Assert.Equal(-60d, samples[2].Value);
    }

    [Theory]
    [InlineData("L3CGEE000")]
    [InlineData("L3ECEA000")]
    public void Gen2BoostUsesItsOwnPressureSourcesAndProtectsLegacyProfiles(string id)
    {
        var root = JsonNode.Parse(File.ReadAllBytes(Data(id, "logger")))!;
        var channels = root["channels"]!.AsArray().ToDictionary(c => c!["id"]!.GetValue<string>(), c => c!);
        var boost = channels["boost_pressure"];
        var sources = boost["calculation"]!["inputs"]!.AsArray().SelectMany(input =>
            channels[input!.GetValue<string>()]["nativeSourceRam"]!.AsArray().Select(address => address!.GetValue<string>()));
        Assert.Equal(sources, boost["nativeSourceRam"]!.AsArray().Select(address => address!.GetValue<string>()));
        var calculation = boost["calculation"]!.AsObject();
        Assert.Equal(255, calculation["inputLimits"]!["manifold_absolute_pressure"]!["exclusiveMaximum"]!.GetValue<int>());
        calculation.Remove("inputLimits");
        var legacy = LoggerDefinition.Parse(JsonSerializer.SerializeToUtf8Bytes(root));
        var now = DateTimeOffset.UnixEpoch;
        var inputs = new Dictionary<string, LoggerSample>
        {
            ["manifold_absolute_pressure"] = new(255, now), ["barometric_pressure"] = new(100, now)
        };
        double Calculate(LoggerDefinition profile) => profile.Calculate("boost_pressure", inputs, now, TimeSpan.FromSeconds(1), TimeSpan.Zero);
        Assert.ThrowsAny<TransportException>(() => Calculate(legacy));
        Assert.Equal(155, Calculate(LoggerDefinition.Speed6));

        calculation["inputLimits"] = JsonNode.Parse("""{"barometric_pressure":{"exclusiveMaximum":100}}""");
        var limited = LoggerDefinition.Parse(JsonSerializer.SerializeToUtf8Bytes(root));
        inputs["manifold_absolute_pressure"] = new(150, now);
        Assert.ThrowsAny<TransportException>(() => Calculate(limited));
        inputs["barometric_pressure"] = new(99, now);
        Assert.Equal(51, Calculate(limited));
    }

    [Fact]
    public void CalculationLimitsRequireKnownInputsAndFiniteNumericBounds()
    {
        var root = JsonNode.Parse(File.ReadAllBytes(Data("L3CGEE000", "logger")))!;
        var calculation = root["channels"]!.AsArray().Single(c => c!["id"]!.GetValue<string>() == "boost_pressure")!["calculation"]!;
        foreach (string limits in new[] { "{}", "[]", """{"unknown":{"exclusiveMaximum":255}}""",
            """{"barometric_pressure":{"exclusiveMaximum":"255"}}""", """{"barometric_pressure":{"exclusiveMaximum":1e999}}""",
            """{"barometric_pressure":{"exclusiveMaximum":255,"other":1}}""" })
        {
            calculation["inputLimits"] = JsonNode.Parse(limits);
            Assert.Throws<InvalidDataException>(() => LoggerDefinition.Parse(JsonSerializer.SerializeToUtf8Bytes(root)));
        }
    }

    private static readonly Dictionary<string, (int Scale, int Gravity)> FuelSlots = new()
    {
        ["L3M7EH000"] = (0x0378E2, 0x030CB4),
        ["L3M7EF000"] = (0x03715E, 0x030488),
        ["L3P4EM000"] = (0x037942, 0x030D14),
        ["L3M6EG000"] = (0x036E5E, 0x030188)
    };

    [Theory]
    [InlineData("L3M7EH000")] [InlineData("L3M7EF000")] [InlineData("L3P4EM000")] [InlineData("L3M6EG000")]
    public void Mazda6FuelRequestUsesOneReadAndRecomputesBothEstimatesFromCurrentCalibration(string id)
    {
        const string mass = "fuel_injection_amount", pulse = "injection_pulsewidth", duty = "injector_duty_cycle";
        var profile = LoggerDefinition.ForCalibration(id)!;
        string[] missing = id == "L3M6EG000"
            ? ["ambient_air_temperature", "catalyst_temperature", "desired_fuel_rail_pressure", "neutral_switch"]
            : ["ambient_air_temperature", "desired_fuel_rail_pressure"];
        Assert.Equal(missing, LoggerDefinition.Speed6.ChannelIds.Except(profile.ChannelIds).Order());
        Assert.Equal(.04, LoggerDefinition.Speed6.Decode(pulse, Convert.FromHexString("6214100005")), 8);
        using var data = Vectors(id);
        using var peer = new Peer(profile, data.RootElement);
        var calibration = new LoggerCalibration(new Dictionary<string, double>(Calibration(data.RootElement).Values)
        {
            ["injector_quantity_scale"] = 103, ["fuel_specific_gravity"] = .74
        }, null).WithCurve("injection_window_degrees", [1000, 6000], [180, 180]);
        var logger = new LiveLogger(profile, calibration, peer, new EcuIdentity("test", "fixture", null, id), [duty, pulse, mass]);
        peer.SetFuelSample(5);
        var readings = logger.ReadFrame().Readings;
        Assert.Equal(40d, readings[mass].Value);
        Assert.Equal(2.78378378, readings[pulse].Value!.Value, 7);
        Assert.Equal(27.83783784, readings[duty].Value!.Value, 7);
        Assert.Equal(new[] { "22000C", "221410" }, peer.Requests.Order());
        peer.SetFuelSample(ushort.MaxValue);
        readings = logger.ReadFrame().Readings;
        Assert.Null(readings[pulse].Value);
        Assert.Null(readings[duty].Value);
        peer.SetFuelSample(0);
        Assert.Equal(0d, logger.ReadFrame().Readings[duty].Value);
    }

    private sealed class Peer(LoggerDefinition profile, JsonElement vectors) : IReadTransport
    {
        private readonly Dictionary<string, byte[]> replies = vectors.GetProperty("vectors").EnumerateArray()
            .Where(v => v.GetProperty("type").GetString() == "decode")
            .GroupBy(v => Convert.ToHexString(profile.RequestFor(v.GetProperty("channel").GetString()!)))
            .ToDictionary(g => g.Key, g => Convert.FromHexString(g.First().GetProperty("responseHex").GetString()!));
        public void SetPressure(byte map, byte baro)
        {
            replies["22F40B"] = [0x62, 0xF4, 0x0B, map];
            replies["22F433"] = [0x62, 0xF4, 0x33, baro];
        }
        public List<string> Requests { get; } = [];
        public void SetFuelSample(ushort raw)
        {
            replies["221410"] = [0x62, 0x14, 0x10, (byte)(raw >> 8), (byte)raw];
            replies["22000C"] = [0x62, 0x00, 0x0C, 0x2E, 0xE0]; // 3000 RPM
        }
        public string Mode => "test";
        public string Adapter => "offline fixture";
        public int ReadChunkSize => 3968;
        public bool ReadAttempted { get; set; }
        public byte[] Exchange(byte[] request)
        {
            DiagnosticProtocol.CheckReadOnly(request, ReadChunkSize);
            string key = Convert.ToHexString(request); Requests.Add(key);
            return request[0] == 1 ? [0x41, .. request.Skip(1).SelectMany(id => new[] { id }.Concat(replies["2200" + id.ToString("X2")].Skip(3)))] : replies[key];
        }
        public void Dispose() { }
    }

    [Theory, MemberData(nameof(Profiles))]
    public void PollingUsesOnlyThisProfilesAvailableQueriesAndRejectsWrongIdentityBeforeIo(string id, int channels, int queries, int vectors)
    {
        var profile = LoggerDefinition.ForCalibration(id)!; using var data = Vectors(id);
        Assert.Equal(vectors, data.RootElement.GetProperty("vectors").GetArrayLength());
        using var peer = new Peer(profile, data.RootElement);
        foreach (string? wrong in new[] { null, "UNKNOWN", id + "1", "L38KEH000 L39SED000", id == "L38KEH000" ? "L39SED000" : "L38KEH000" })
            Assert.Throws<TransportException>(() => new LiveLogger(profile, Calibration(data.RootElement), peer,
                new EcuIdentity("test", "fixture", null, wrong), profile.ChannelIds));
        Assert.Empty(peer.Requests);
        var logger = new LiveLogger(profile, Calibration(data.RootElement), peer,
            new EcuIdentity("test", "fixture", null, "SW-" + id + ".HEX"), profile.ChannelIds);
        var frame = logger.ReadFrame();
        Assert.Equal(channels, frame.Readings.Count); Assert.Equal(queries, logger.UngroupedQueryCount); Assert.Equal(id is "L3CGEE000" or "L3ECEA000" ? queries : queries - 4, peer.Requests.Count);
        Assert.Equal(profile.QueryIds.Order(), peer.Requests.SelectMany(r => r.StartsWith("01", StringComparison.Ordinal) ? Convert.FromHexString(r[2..]).Select(pid => "00" + pid.ToString("X2")) : new[] { r[2..] }).Order());
        Assert.All(frame.Readings.Values, reading => AssertCalculatedWindowOrOk(id, reading));
        foreach (var missing in profile.UnavailableChannels) Assert.DoesNotContain(missing.Id, frame.Readings.Keys);
        Assert.False(peer.ReadAttempted);
    }

    [Theory, MemberData(nameof(Profiles))]
    public void BindingUsesOwnCalibrationSlotsAndProtectsEveryCodeGuard(string id, int channels, int queries, int vectors)
    {
        var node = JsonNode.Parse(File.ReadAllText(Data(id, "logger")))!;
        byte[] image = Enumerable.Repeat((byte)0xA5, 1_048_576).ToArray();
        Encoding.ASCII.GetBytes("SW-" + id + ".HEX").CopyTo(image, 0x100);
        var romProfile = RomInspector.KnownProfiles.Single(p => p.Calibration == id);
        if (romProfile.Family == "Gen2") Encoding.ASCII.GetBytes(romProfile.Identity).CopyTo(image, romProfile.IdentityOffset);
        var bindings = node["calibration"]!["bindings"]!;
        int Offset(JsonNode source) => Convert.ToInt32(source["offset"]!.GetValue<string>()[2..], 16);
        var gainSources = bindings["map_gain_kpa_per_v"]!["sources"]!.AsArray();
        int first = Offset(gainSources[0]!), second = Offset(gainSources[1]!);
        int subtract = Offset(bindings["map_offset_kpa"]!["sources"]![0]!);
        void Write(int address, float value) => BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(address, 4), BitConverter.SingleToInt32Bits(value));
        Write(first, 250); Write(second, .25f); Write(subtract, 3);
        bool usesMass = FuelSlots.TryGetValue(id, out var fuel);
        if (usesMass)
        {
            image[fuel.Scale] = 103;
            Write(fuel.Gravity, .74f);
        }
        var window = bindings["injection_window_degrees"];
        int windowStart = 0, windowEnd = 0, windowCount = 0;
        if (window is not null)
        {
            windowStart = Offset(window["startPhaseMaximum"]!);
            windowEnd = Offset(window["capacityEndPhaseMinimum"]!);
            windowCount = window["startPhaseMaximum"]!["count"]!.GetValue<int>();
            for (int i = 0; i < windowCount; i++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(image.AsSpan(windowStart + 2 * i, 2), 8000);
                BinaryPrimitives.WriteUInt16BigEndian(image.AsSpan(windowEnd + 2 * i, 2), 2000);
            }
        }
        foreach (var fingerprint in node["codeFingerprints"]!.AsArray())
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var range in fingerprint!["ranges"]!.AsArray())
            {
                int start = Convert.ToInt32(range!["start"]!.GetValue<string>()[2..], 16), length = range["length"]!.GetValue<int>();
                Assert.DoesNotContain(new[] { first, second, subtract }, slot => slot < start + length && slot + 4 > start);
                if (windowCount > 0)
                {
                    Assert.False(windowStart < start + length && windowStart + windowCount * 2 > start);
                    Assert.False(windowEnd < start + length && windowEnd + windowCount * 2 > start);
                }
                hash.AppendData(image.AsSpan(start, length));
            }
            fingerprint["sha256"] = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        }
        var profile = LoggerDefinition.Parse(Encoding.UTF8.GetBytes(node.ToJsonString()));
        Assert.Equal(channels, profile.ChannelIds.Count); Assert.Equal(queries, profile.QueryIds.Count);
        using var vectorData = Vectors(id); Assert.Equal(vectors, vectorData.RootElement.GetProperty("vectors").GetArrayLength());
        Assert.Equal(62.5, profile.BindRom(image).Values["map_gain_kpa_per_v"]);
        Assert.Equal(3, profile.BindRom(image).Values["map_offset_kpa"]);
        Write(first, 300); Assert.Equal(75, profile.BindRom(image).Values["map_gain_kpa_per_v"]);
        if (usesMass)
        {
            var now = DateTimeOffset.UnixEpoch;
            double Pulse() => profile.Calculate("injection_pulsewidth", new Dictionary<string, LoggerSample>
                { ["fuel_injection_amount"] = new(40, now) }, now, TimeSpan.FromSeconds(1), TimeSpan.Zero, profile.BindRom(image));
            Assert.Equal(2.783784, Pulse(), 6);
            image[fuel.Scale] = 120;
            Write(fuel.Gravity, .80f);
            Assert.Equal(3, Pulse(), 6);
            image[fuel.Scale] = 0;
            Assert.Throws<InvalidDataException>(() => profile.BindRom(image));
            image[fuel.Scale] = 103;
            foreach (float invalid in new[] { 0, -1, float.NaN, float.PositiveInfinity })
            {
                Write(fuel.Gravity, invalid);
                Assert.Throws<InvalidDataException>(() => profile.BindRom(image));
            }
            Write(fuel.Gravity, .74f);
        }
        if (window is not null)
            Assert.Equal(6000 * window["scale"]!.GetValue<double>(), profile.BindRom(image).Curves["injection_window_degrees"].At(3000));
        foreach (var fingerprint in node["codeFingerprints"]!.AsArray())
        {
            int start = Convert.ToInt32(fingerprint!["ranges"]![0]!["start"]!.GetValue<string>()[2..], 16);
            image[start] ^= 1; Assert.Throws<InvalidDataException>(() => profile.BindRom(image)); image[start] ^= 1;
        }
        image[romProfile.Family == "Gen2" ? romProfile.IdentityOffset : 0x103] = (byte)'X'; Assert.Throws<InvalidDataException>(() => profile.BindRom(image));
    }

    [Fact]
    public void UnknownAndAmbiguousImagesCannotSelectAnotherProfile()
    {
        Assert.Null(LoggerDefinition.ForCalibration(null)); Assert.Null(LoggerDefinition.ForCalibration("UNKNOWN"));
        Assert.Null(LoggerDefinition.ForCalibration("L38KEH000 L39SED000"));
        byte[] image = new byte[1_048_576];
        Assert.Throws<InvalidDataException>(() => LoggerDefinition.BindKnownRom(image));
        Encoding.ASCII.GetBytes("SW-L38KEH000.HEX SW-L39SED000.HEX").CopyTo(image, 0x100);
        Assert.Throws<InvalidDataException>(() => LoggerDefinition.BindKnownRom(image));
    }

    private static LoggerCalibration VectorCalibration(JsonElement vector, LoggerCalibration calibration)
    {
        if (vector.TryGetProperty("fuelCalibration", out var fuel))
            return new LoggerCalibration(new Dictionary<string, double>(calibration.Values)
            {
                ["injector_quantity_scale"] = fuel.GetProperty("injector_quantity_scale").GetDouble(),
                ["fuel_specific_gravity"] = fuel.GetProperty("fuel_specific_gravity").GetDouble()
            }, null);
        if (!vector.TryGetProperty("curve", out var curve)) return calibration;
        return calibration.WithCurve("injection_window_degrees",
            curve.GetProperty("breakpointsRpm").EnumerateArray().Select(item => item.GetDouble()).ToArray(),
            curve.GetProperty("degrees").EnumerateArray().Select(item => item.GetDouble()).ToArray());
    }

    private static void AssertCalculatedWindowOrOk(string id, LoggerReading reading)
    {
        if (reading.Channel is "injection_window_degrees" or "maximum_injection_pulse" or "injector_duty_cycle" ||
            (FuelSlots.ContainsKey(id) && reading.Channel == "injection_pulsewidth"))
        {
            Assert.Null(reading.Value);
            Assert.Contains("unavailable", reading.Status, StringComparison.OrdinalIgnoreCase);
            return;
        }
        Assert.NotNull(reading.Value);
        Assert.Equal("OK", reading.Status);
    }
}
