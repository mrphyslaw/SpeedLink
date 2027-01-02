using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using SpeedLink.Core;
using SpeedLink.VpicBuild;
using Xunit.Abstractions;

namespace SpeedLink.Tests;

public sealed class VinWorkflowTests
{
    [Fact]
    public void CheckDigitMatchesTheNhtsaExamples()
    {
        Assert.True(VinCheckDigit.IsValid("JM1GG12L861000001", carMpvLightTruck: true));
        Assert.True(VinCheckDigit.IsValid("JM1BK34L281000001", carMpvLightTruck: true));
        Assert.True(VinCheckDigit.IsValid("JM3ER293180000001", carMpvLightTruck: true));
        Assert.False(VinCheckDigit.IsValid("JM1GG12L061000001", carMpvLightTruck: true));
        Assert.Equal("", VinCheckDigit.Compute("GG3P123456", true));
    }

    [Fact]
    public void FailedDecodeDoesNotChangeCalibration()
    {
        VinDecode decoded = Sample("TOYOTA", check: false);
        Assert.False(decoded.SelectsWorkflow);
        Assert.Equal(ConfirmedVehicle.None, VinConfirmation.FromDecode(decoded));
        Assert.Equal("L3M6EG000", VinConfirmation.KeepCalibration("L3M6EG000", decoded));
        Assert.Equal("L37JEF000", VinConfirmation.KeepCalibration("L37JEF000", decoded));
    }

    [Fact]
    public void UnknownVinDoesNotChangeCalibration()
    {
        VinDecode decoded = Sample(null, inCatalog: false);
        Assert.False(decoded.SelectsWorkflow);
        Assert.Equal("L3CGEE000", VinConfirmation.KeepCalibration("L3CGEE000", decoded));
        Assert.Equal(ConfirmedVehicle.None, VinConfirmation.FromDecode(decoded));
    }

    [Fact]
    public void ChassisIdIsNotDecoded()
    {
        Assert.Null(TryDecodeLength("GG3P123456"));
        var identity = new EcuIdentity("synthetic", "adapter", null, "L3M6EG000") { ChassisId = "GG3P123456" };
        string line = VinPresentation.IdentityLine(identity, null);
        Assert.Contains("Chassis ID: GG3P123456", line);
        Assert.Contains("VIN decode skipped", line);
        Assert.DoesNotContain("Confirmed", line);
    }

    [Fact]
    public void ConfirmationAcceptsOnlySupportedTurboModels()
    {
        Assert.Equal(ConfirmedVehicle.Mazdaspeed3, VinConfirmation.FromDecode(Sample("MAZDA") with { Model = "Mazda3", Engine = "2.3L turbo", DisplacementLiters = "2.3", Turbo = "Yes" }));
        Assert.Equal(ConfirmedVehicle.Mazdaspeed6, VinConfirmation.FromDecode(Sample("MAZDA") with { Model = "Mazda6", Engine = "2.3L turbo", DisplacementLiters = "2.3", Turbo = "Yes" }));
        Assert.Equal(ConfirmedVehicle.Cx7Turbo, VinConfirmation.FromDecode(Sample("MAZDA") with { Model = "CX-7", Engine = "2.3L turbo", DisplacementLiters = "2.3", Turbo = "Yes" }));
        Assert.Equal(ConfirmedVehicle.None, VinConfirmation.FromDecode(Sample("MAZDA") with { Model = "Mazda3", Engine = "2.0L", DisplacementLiters = "2.0", Turbo = "No" }));
        Assert.Equal(ConfirmedVehicle.None, VinConfirmation.FromDecode(Sample("MAZDA") with { Model = "CX-7", Engine = "2.5L", DisplacementLiters = "2.5", Turbo = "No" }));
        Assert.Equal(ConfirmedVehicle.None, VinConfirmation.FromDecode(Sample("NISSAN") with { Model = "350Z", Engine = "3.5L", Turbo = "No" }));
        Assert.Equal("L39SED000", VinConfirmation.KeepCalibration("L39SED000", Sample("MAZDA") with { Model = "CX-7" }));
    }

    [Fact]
    public void DownloadsPageSelectsTheCurrentPlainRelease()
    {
        const string html = """
            <a href="/downloads/vPICList_lite_2025_12.plain.zip">old</a>
            <span>updated on 12/01/2025</span>
            <a href="/downloads/vPICList_lite_2026_11.plain.zip">plain</a>
            <span>PostgreSQL plain backup file "vPICList_lite_2026_11.plain.zip" updated on 11/14/2026</span>
            """;
        VpicRelease release = VpicDatabaseBuilder.ParseDownloadsPage(html);
        Assert.Equal("vPICList_lite_2026_11.plain.zip", release.FileName);
        Assert.Equal("https://vpic.nhtsa.dot.gov/downloads/vPICList_lite_2026_11.plain.zip", release.DownloadUrl);
        Assert.Equal("2026-11-14", release.ReleaseDate);
    }

    [Fact]
    public void ExtractionReusesTheSameGzipHash()
    {
        VinCatalog.EnsureNative();
        string root = Path.Combine(Path.GetTempPath(), "speedlink-vpic-extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string source = Path.Combine(root, "source.sqlite");
        using (var connection = new SqliteConnection("Data Source=" + source))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE source(product TEXT); INSERT INTO source VALUES ('NHTSA vPICList_lite');";
            command.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        string gzipPath = Path.Combine(root, "source.gz");
        using (var input = File.OpenRead(source))
        using (var output = File.Create(gzipPath))
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize))
            input.CopyTo(gzip);
        string destination = Path.Combine(root, "vpic.sqlite");
        using (var stream = File.OpenRead(gzipPath)) VinCatalog.EnsureExtracted(stream, destination);
        var frozen = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(destination, frozen);
        File.SetLastWriteTimeUtc(destination + ".sha256", frozen);
        using (var stream = File.OpenRead(gzipPath)) VinCatalog.EnsureExtracted(stream, destination);
        Assert.Equal(frozen, File.GetLastWriteTimeUtc(destination));
        using var check = new SqliteConnection("Data Source=" + destination + ";Mode=ReadOnly");
        check.Open();
        using var read = check.CreateCommand();
        read.CommandText = "SELECT product FROM source";
        Assert.Equal("NHTSA vPICList_lite", read.ExecuteScalar());
    }

    static VinDecode? TryDecodeLength(string value) => value.Length == 17 ? VinDecode.NotDecoded(value) : null;

    static VinDecode Sample(string? make, bool check = true, bool inCatalog = true) => new(
        "JM1BK34L281000001", check, inCatalog && make is not null, 2008, make, "Mazda3", "2.3L turbo",
        "4x2", "2.3", "Yes", null, null, "Gasoline", "4", "In-Line");
}

public sealed class VpicCatalogFixture : IDisposable
{
    public VpicCatalogFixture()
    {
        string cache = Path.Combine(Path.GetTempPath(), "speedlink-vpic-test");
        Directory.CreateDirectory(cache);
        string gzip = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "SpeedLink.Desktop", "Assets", "vpic.sqlite.gz");
        gzip = Path.GetFullPath(gzip);
        string? sql = Environment.GetEnvironmentVariable("SPEEDLINK_VPIC_SQL");
        if (!string.IsNullOrWhiteSpace(sql))
            Result = VpicDatabaseBuilder.BuildFromSql(sql, Path.Combine(cache, "vpic.sqlite"), Path.Combine(cache, "vpic.sqlite.gz"), "2026-11-14");
        else if (File.Exists(gzip))
        {
            string sqlite = Path.Combine(cache, "from-gzip.sqlite");
            using var stream = File.OpenRead(gzip);
            VinCatalog.EnsureExtracted(stream, sqlite);
            Result = new VpicBuildResult(sqlite, gzip, new FileInfo(sqlite).Length, new FileInfo(gzip).Length, "embedded", 0);
        }
        else
            Result = VpicDatabaseBuilder.DownloadAndBuildAsync(cache, Path.Combine(cache, "vpic.sqlite.gz")).GetAwaiter().GetResult();
        Decoder = VinDecoder.Open(Result.SqlitePath);
    }

    public VpicBuildResult Result { get; }
    public VinDecoder Decoder { get; }
    public void Dispose() => Decoder.Dispose();
}

public sealed class VpicCatalogTests(VpicCatalogFixture fixture, ITestOutputHelper output) : IClassFixture<VpicCatalogFixture>
{
    [Fact]
    public void CatalogIsTheDecodeSubset()
    {
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"sqlite {fixture.Result.SqliteBytes}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"gzip {fixture.Result.GzipBytes}"));
        Assert.InRange(fixture.Result.SqliteBytes, 40_000_000, 120_000_000);
        Assert.InRange(fixture.Result.GzipBytes, 8_000_000, 40_000_000);
        Assert.True(fixture.Result.GzipBytes < fixture.Result.SqliteBytes);
        using var connection = new SqliteConnection("Data Source=" + fixture.Result.SqlitePath + ";Mode=ReadOnly");
        connection.Open();
        using var tables = connection.CreateCommand();
        tables.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'wmiyearvalidchars'";
        Assert.Null(tables.ExecuteScalar());
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT product, credit FROM source";
        using var reader = source.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal(VpicDatabaseBuilder.Product, reader.GetString(0));
        Assert.Equal(VpicDatabaseBuilder.Credit, reader.GetString(1));
    }

    [Fact]
    public void DecodesMazdaspeed3SampleVin()
    {
        VinDecode decoded = fixture.Decoder.Decode(Mazdaspeed3Vin);
        output.WriteLine($"Mazdaspeed3 {decoded.Year} {decoded.Make} {decoded.Model} {decoded.Engine} turbo {decoded.Turbo} liters {decoded.DisplacementLiters}");
        Assert.True(decoded.CheckDigitValid);
        Assert.True(decoded.SelectsWorkflow);
        Assert.Equal("MAZDA", decoded.Make);
        Assert.Equal(ConfirmedVehicle.Mazdaspeed3, VinConfirmation.FromDecode(decoded));
        Assert.Equal("L39SED000", VinConfirmation.KeepCalibration("L39SED000", decoded));
    }

    [Fact]
    public void DecodesMazdaspeed6SampleVin()
    {
        VinDecode decoded = fixture.Decoder.Decode(Mazdaspeed6Vin);
        output.WriteLine($"Mazdaspeed6 {decoded.Year} {decoded.Make} {decoded.Model} {decoded.Engine} turbo {decoded.Turbo} liters {decoded.DisplacementLiters}");
        Assert.True(decoded.CheckDigitValid);
        Assert.True(decoded.SelectsWorkflow);
        Assert.Equal("MAZDA", decoded.Make);
        Assert.Equal(ConfirmedVehicle.Mazdaspeed6, VinConfirmation.FromDecode(decoded));
        Assert.Equal("L3M6EG000", VinConfirmation.KeepCalibration("L3M6EG000", decoded));
    }

    [Fact]
    public void DecodesCx7TurboSampleVin()
    {
        VinDecode decoded = fixture.Decoder.Decode(Cx7Vin);
        output.WriteLine($"CX-7 {decoded.Year} {decoded.Make} {decoded.Model} {decoded.Engine} turbo {decoded.Turbo} liters {decoded.DisplacementLiters}");
        Assert.True(decoded.CheckDigitValid);
        Assert.True(decoded.SelectsWorkflow);
        Assert.Equal("MAZDA", decoded.Make);
        Assert.Equal(ConfirmedVehicle.Cx7Turbo, VinConfirmation.FromDecode(decoded));
        Assert.Equal("L37JEF000", VinConfirmation.KeepCalibration("L37JEF000", decoded));
    }

    [Fact]
    public void RejectedVinDoesNotSelectAWorkflow()
    {
        VinDecode badDigit = fixture.Decoder.Decode(Mazdaspeed6Vin[..8] + (Mazdaspeed6Vin[8] == '0' ? "1" : "0") + Mazdaspeed6Vin[9..]);
        Assert.False(badDigit.CheckDigitValid);
        Assert.False(badDigit.SelectsWorkflow);
        Assert.Equal("L3M6EG000", VinConfirmation.KeepCalibration("L3M6EG000", badDigit));
        VinDecode unknown = fixture.Decoder.Decode(WithCheckDigit("9ZZABCDEFA2345678"));
        output.WriteLine($"unknown WMI in catalog {unknown.InCatalog} make {unknown.Make}");
        Assert.False(unknown.InCatalog);
        Assert.False(unknown.SelectsWorkflow);
        Assert.Equal(ConfirmedVehicle.None, VinConfirmation.FromDecode(unknown));
    }

    // Synthetic serials with valid check digits. Not customer identifiers.
    internal const string Mazdaspeed3Vin = "JM1BK34L281000001";
    internal const string Mazdaspeed6Vin = "JM1GG12L861000001";
    internal const string Cx7Vin = "JM3ER293180000001";

    static string WithCheckDigit(string template)
    {
        foreach (char digit in "0123456789X")
        {
            char[] chars = template.ToCharArray();
            chars[8] = digit;
            string vin = new string(chars);
            if (VinCheckDigit.IsValid(vin, carMpvLightTruck: true)) return vin;
        }
        throw new InvalidOperationException("Could not build a check digit.");
    }
}
