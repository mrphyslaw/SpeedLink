namespace SpeedLink.Core;

public enum DtcMake { Unknown, Mazda }

public static class DtcDescriptions
{
    public const string Repository = "https://github.com/Wal33D/dtc-database";
    public const string Commit = "04c43d72e7db7197658b6f72fe582c5076d9eee8";
    public const string ManufacturerRepository = "https://github.com/kees/scantool";
    public const string ManufacturerCommit = "ce6257abd33887ec7acb6abb7ee76c021425e3ab";
    private static readonly Dictionary<string, string> generic = Load("SpeedLink.Core.DtcGeneric.txt");
    private static readonly Dictionary<string, string> mazda = Load("SpeedLink.Core.DtcMazda.txt");

    public static int GenericCount => generic.Count;
    public static int MazdaCount => mazda.Count;

    public static string? Generic(string code) => generic.GetValueOrDefault(code);
    public static string? Mazda(string code) => mazda.GetValueOrDefault(code);

    public static DtcMake MakeFor(string? calibration)
    {
        if (string.IsNullOrWhiteSpace(calibration)) return DtcMake.Unknown;
        if (RomInspector.KnownProfiles.Any(profile => RomInspector.MatchesCalibrationId(profile, calibration)))
            return DtcMake.Mazda;
        return DtcMake.Unknown;
    }

    public static string? ForMake(DtcMake make, string code) => make == DtcMake.Mazda ? Mazda(code) : null;

    public static string Shown(string code, string? description) =>
        string.IsNullOrWhiteSpace(description) ? code : description;

    private static Dictionary<string, string> Load(string name)
    {
        using var stream = typeof(DtcDescriptions).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("DTC descriptions are missing: " + name);
        using var reader = new StreamReader(stream);
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            int tab = line.IndexOf('\t');
            if (tab != 5 || line.Length < 7) throw new InvalidDataException("Malformed DTC row in " + name);
            rows.Add(line[..5], line[(tab + 1)..]);
        }
        return rows;
    }
}
