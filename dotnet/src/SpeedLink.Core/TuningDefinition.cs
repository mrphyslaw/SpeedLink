using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace SpeedLink.Core;

public sealed record TuningAxis(string Name, double[] Values);
public sealed record TuningState(string Name, ulong Value);

/// <summary>ROM storage is row-major: X varies fastest. Static axes are display metadata, never writes.</summary>
public sealed class TuningTable
{
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string Kind { get; init; }
    public required string Storage { get; init; }
    public required string Units { get; init; }
    public required string Description { get; init; }
    public required string Format { get; init; }
    public required int Address { get; init; }
    public required int Columns { get; init; }
    public required int Rows { get; init; }
    public required bool BigEndian { get; init; }
    public int[] Bits { get; init; } = [];
    public string[] BitNames { get; init; } = [];
    public int? Bit => Bits.Length == 0 ? null : Bits[0];
    public required Func<double, double> Decode { get; init; }
    public required Func<double, double> Encode { get; init; }
    public required TuningAxis X { get; init; }
    public required TuningAxis Y { get; init; }
    public TuningState[] States { get; init; } = [];
    public int Width => Storage switch { "float" or "uint32" or "int32" => 4, "uint16" or "int16" => 2, "uint8" or "int8" => 1, _ => throw new InvalidDataException("Unsupported storage.") };
    public int Count => checked(Columns * Rows);
    public int End => checked(Address + Width * (Bits.Length > 0 ? 1 : Count));
    public int AddressAt(int index) => Address + (Bits.Length > 0 ? 0 : index * Width);
    public IReadOnlyList<string> FormerNames { get; init; } = [];
    public string SharedEditNotice => FormerNames.Count == 2 ? $"One edit changes both {FormerNames[0]} and {FormerNames[1]}." : "";
    internal IReadOnlyList<string> StorageGroup { get; set; } = [];
    public IEnumerable<string> SharedStorageNames => StorageGroup.Where(name => name != Name);
    public bool IsChoice => Kind is "Switch" or "BitwiseSwitch";
    public string Display(double value) => double.IsFinite(value) ? value.ToString("G10", CultureInfo.InvariantCulture) : "Invalid";
    public string Compact(double value)
    {
        if (!double.IsFinite(value)) return "Invalid";
        int point = Format.IndexOf('.');
        int decimals = point < 0 ? 3 : Math.Clamp(Format[(point + 1)..].TakeWhile(c => c is '0' or '#').Count(), 0, 4);
        string result = value.ToString(decimals == 0 ? "0" : "0." + new string('#', decimals), CultureInfo.InvariantCulture);
        return result.Length > 9 || value != 0 && double.TryParse(result, CultureInfo.InvariantCulture, out double rounded) && rounded == 0 ? value.ToString("G4", CultureInfo.InvariantCulture) : result;
    }
}

public sealed class TuningDefinition
{
    private static readonly Lazy<IReadOnlyDictionary<string, (string Units, string Description)>> gen2DisplayHelp = new(() =>
    {
        // Share the established Gen 2 explanations for the same native controls.
        // Keep the imported XML, addresses, dimensions and scaling intact.
        using var stream = typeof(TuningDefinition).Assembly.GetManifestResourceStream("SpeedLink.Core.Tuning.L3CGEE000.xml")!;
        return XDocument.Load(stream).Root!.Element("rom")!.Elements("table")
            .Where(t => (string?)t.Attribute("name") is "Knock Retard Additive" or "Knock Retard Multiplier" or "Injector Base Pulsewidth - 1" or "Injector Base Pulsewidth - 2")
            .ToDictionary(t => (string)t.Attribute("name")!, t => ((string)t.Element("scaling")!.Attribute("units")!, t.Element("description")!.Value));
    });
    public required string Calibration { get; init; }
    public required string Model { get; init; }
    public required string Version { get; init; }
    public required int IdentityAddress { get; init; }
    public required string Identity { get; init; }
    public required IReadOnlyList<TuningTable> Tables { get; init; }
    public static IReadOnlyList<TuningDefinition> Known { get; } = LoadKnown();
    public bool Matches(ReadOnlySpan<byte> image) => image.Length == RomInspector.RomSize &&
        IdentityAddress >= 0 && IdentityAddress + Identity.Length <= image.Length &&
        image.Slice(IdentityAddress, Identity.Length).SequenceEqual(Encoding.ASCII.GetBytes(Identity));
    private static IReadOnlyList<TuningDefinition> LoadKnown()
    {
        var assembly = typeof(TuningDefinition).Assembly;
        return Array.AsReadOnly(assembly.GetManifestResourceNames().Where(n => n.StartsWith("SpeedLink.Core.Tuning.", StringComparison.Ordinal)).Order().Select(n =>
        {
            using var stream = assembly.GetManifestResourceStream(n)!;
            return Parse(stream);
        }).ToArray());
    }
    public static TuningDefinition Parse(Stream input)
    {
        using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8_000_000 });
        var root = XDocument.Load(reader).Root;
        if (root?.Name != "roms" || root.Elements().Count() != 1 || root.Element("rom") is not { } rom || rom.Attribute("base") is not null)
            throw new InvalidDataException("A complete, standalone definition for one ROM is required.");
        var id = rom.Element("romid") ?? throw new InvalidDataException("ROM identity missing.");
        string Text(string name) => id.Element(name)?.Value ?? throw new InvalidDataException("Missing " + name);
        static string Attr(XElement node, string name) => node.Attribute(name)?.Value ?? throw new InvalidDataException("Missing " + name);
        static int Address(string text) => int.Parse(text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
        static TuningAxis Axis(XElement node, string type, int count)
        {
            var axis = node.Elements("table").SingleOrDefault(t => (string?)t.Attribute("type") == type);
            if (axis is null)
            {
                if (count != 1) throw new InvalidDataException("Missing static axis.");
                return new("", [0]);
            }
            var values = axis.Elements("data").Select(d => Number(d.Value)).ToArray();
            if (values.Length != count || values.Any(v => !double.IsFinite(v))) throw new InvalidDataException("Axis dimensions do not match.");
            return new((string?)axis.Attribute("name") ?? "Axis", values);
        }
        var nodes = rom.Elements("table").ToArray();
        if (nodes.Length is < 1 or > 4096) throw new InvalidDataException("Unexpected table count.");
        var aliases = MazdaSharedMaps.Consolidate(Text("internalidstring"), nodes);
        var tables = rom.Elements("table").Select(node =>
        {
            var kind = Attr(node, "type");
            if (kind is not ("1D" or "2D" or "3D" or "Switch" or "BitwiseSwitch")) throw new InvalidDataException("Unsupported table type: " + kind);
            var scaling = node.Element("scaling") ?? throw new InvalidDataException("Missing scaling.");
            var bits = node.Elements("bit").Select(b => int.Parse(Attr(b, "position"), CultureInfo.InvariantCulture)).ToArray();
            var columns = kind == "BitwiseSwitch" ? 1 : int.Parse(Attr(node, "sizex"), CultureInfo.InvariantCulture);
            var rows = kind == "BitwiseSwitch" ? bits.Length : int.Parse((string?)node.Attribute("sizey") ?? "1", CultureInfo.InvariantCulture);
            if (columns < 1 || rows < 1 || (long)columns * rows > 16384 ||
                node.Elements("table").Any(t => (string?)t.Attribute("type") is not ("Static X Axis" or "Static Y Axis")))
                throw new InvalidDataException("Invalid dimensions or unsupported dynamic axes.");
            var endian = Attr(node, "endian");
            if (endian is not ("big" or "little")) throw new InvalidDataException("Invalid byte order.");
            string units = ((string?)scaling.Attribute("units") ?? "").Replace(" (UI label)", "", StringComparison.Ordinal);
            string description = node.Element("description")?.Value ?? "";
            if (Text("internalidstring") == "L3ECEA000L3T6020" && gen2DisplayHelp.Value.TryGetValue(Attr(node, "name"), out var help))
            { units = help.Units; description = help.Description; }
            var result = new TuningTable
            {
                FormerNames = aliases.GetValueOrDefault(node) ?? [],
                Name = Attr(node, "name"), Category = Attr(node, "category"), Kind = kind,
                Storage = Attr(node, "storagetype"), Address = Address(Attr(node, "storageaddress")),
                Columns = columns, Rows = rows, BigEndian = endian == "big",
                Units = units, Format = (string?)scaling.Attribute("format") ?? "0.####",
                Description = description,
                Decode = ScalingExpression.Compile(Attr(scaling, "expression")), Encode = ScalingExpression.Compile(Attr(scaling, "to_byte")),
                Bits = bits, BitNames = node.Elements("bit").Select(b => Attr(b, "name")).ToArray(),
                States = node.Elements("state").Select(s => new TuningState(Attr(s, "name"), ulong.Parse(Attr(s, "data"), NumberStyles.HexNumber, CultureInfo.InvariantCulture))).ToArray(),
                X = Axis(node, "Static X Axis", columns), Y = kind == "BitwiseSwitch" ? new("Control", Enumerable.Range(0, rows).Select(i => (double)i).ToArray()) : Axis(node, "Static Y Axis", rows)
            };
            if (columns < 1 || rows < 1 || result.Count > 16384 || result.Address < RomInspector.BootSize || result.End > RomInspector.RomSize - 2 ||
                result.Bits.Any(b => b < 0 || b >= result.Width * 8) || result.Bits.Distinct().Count() != result.Bits.Length ||
                kind == "BitwiseSwitch" && result.Bit is null || kind == "Switch" && (result.Count != 1 || result.States.Length < 2))
                throw new InvalidDataException("Invalid tuning storage: " + result.Name);
            return result;
        }).OrderBy(t => t.Category, NaturalOrder.Instance).ThenBy(t => t.Name, NaturalOrder.Instance).ToArray();
        if (tables.Select(t => t.Name).Distinct().Count() != tables.Length) throw new InvalidDataException("Duplicate table names.");
        // Only complete numeric value ranges in this Mazda definition qualify.
        // Separate switches can legitimately occupy different bits in the same byte.
        foreach (var group in tables.Where(t => !t.IsChoice && t.Bit is null)
                     .GroupBy(t => (t.Address, t.End)).Where(g => g.Count() > 1))
        {
            var names = group.Select(t => t.Name).ToArray();
            foreach (var table in group) table.StorageGroup = names;
        }
        var identity = Text("internalidstring");
        if (identity.Length is < 9 or > 128 || identity.Any(c => c < 32 || c > 126) ||
            identity[..9].Any(c => !"ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Contains(c)) ||
            tables.Sum(t => (long)t.Count) > 1_000_000)
            throw new InvalidDataException("Invalid ROM identity or table size.");
        return new() { Calibration = identity[..9], Identity = identity, IdentityAddress = Address(Text("internalidaddress")), Model = Text("model"), Version = Text("version"), Tables = Array.AsReadOnly(tables) };
    }
}

public sealed class NaturalOrder : IComparer<string>
{
    public static NaturalOrder Instance { get; } = new();
    public int Compare(string? a, string? b)
    {
        var x = Regex.Split(a ?? "", "([0-9]+)"); var y = Regex.Split(b ?? "", "([0-9]+)");
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            int c = double.TryParse(x[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && double.TryParse(y[i], NumberStyles.None, CultureInfo.InvariantCulture, out var m)
                ? n.CompareTo(m) : StringComparer.OrdinalIgnoreCase.Compare(x[i], y[i]);
            if (c != 0) return c;
        }
        return x.Length.CompareTo(y.Length);
    }
}

/// <summary>Small, non-executable expression grammar used by the bundled RomRaider definitions.</summary>
internal sealed class ScalingExpression(string expression)
{
    private int at;
    public static Func<double, double> Compile(string expression)
    {
        if (expression.Length > 1024) throw new InvalidDataException("Scaling too long.");
        int depth = 0;
        foreach (char c in expression)
        {
            if (c == '(' && ++depth > 64) throw new InvalidDataException("Scaling nesting is too deep.");
            if (c == ')') depth--;
        }
        var parser = new ScalingExpression(expression); var result = parser.Compare(); parser.Space();
        if (parser.at != expression.Length) throw new InvalidDataException("Invalid scaling: " + expression);
        return result;
    }
    private void Space() { while (at < expression.Length && char.IsWhiteSpace(expression[at])) at++; }
    private bool Take(char c) { Space(); if (at >= expression.Length || expression[at] != c) return false; at++; return true; }
    private void Need(char c) { if (!Take(c)) throw new InvalidDataException("Invalid scaling expression."); }
    private Func<double, double> Compare()
    {
        var left = Sum(); if (!Take('>')) return left; var right = Sum(); return x => left(x) > right(x) ? 1 : 0;
    }
    private Func<double, double> Sum()
    {
        var left = Product();
        while (true) { if (Take('+')) { var a = left; var b = Product(); left = x => a(x) + b(x); } else if (Take('-')) { var a = left; var b = Product(); left = x => a(x) - b(x); } else return left; }
    }
    private Func<double, double> Product()
    {
        var left = Atom();
        while (true) { if (Take('*')) { var a = left; var b = Atom(); left = x => a(x) * b(x); } else if (Take('/')) { var a = left; var b = Atom(); left = x => a(x) / b(x); } else return left; }
    }
    private Func<double, double> Atom()
    {
        if (Take('-')) { var value = Atom(); return x => -value(x); }
        if (Take('+')) return Atom();
        if (Take('(')) { var value = Compare(); Need(')'); return value; }
        Space();
        if (at < expression.Length && char.IsLetter(expression[at]))
        {
            int start = at; while (at < expression.Length && char.IsLetter(expression[at])) at++;
            string name = expression[start..at]; if (name == "x") return x => x;
            Need('('); var a = Compare();
            if (name == "abs") { Need(')'); return x => Math.Abs(a(x)); }
            Need(','); var b = Compare();
            if (name == "mod") { Need(')'); return x => a(x) % b(x); }
            if (name == "if") { Need(','); var c = Compare(); Need(')'); return x => a(x) != 0 ? b(x) : c(x); }
            throw new InvalidDataException("Unknown scaling function.");
        }
        int begin = at;
        while (at < expression.Length && (char.IsDigit(expression[at]) || expression[at] == '.')) at++;
        if (at < expression.Length && expression[at] is 'E' or 'e') { at++; if (at < expression.Length && expression[at] is '+' or '-') at++; while (at < expression.Length && char.IsDigit(expression[at])) at++; }
        if (!double.TryParse(expression[begin..at], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)) throw new InvalidDataException("Invalid scaling number.");
        return _ => number;
    }
}
