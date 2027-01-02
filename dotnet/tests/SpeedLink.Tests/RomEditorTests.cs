using System.Buffers.Binary;
using System.Text;
using SpeedLink.Core;

namespace SpeedLink.Tests;

public sealed class RomEditorTests
{
    public static IEnumerable<object[]> Profiles => Fixture.Profiles.Where(p => p.Family == "Gen1").Select(p => new object[] { p.Calibration });
    private static RomEditor Open(string calibration)
    {
        var profile = Fixture.Profiles.Single(p => p.Calibration == calibration);
        return new(Fixture.Image(profile), Path.Combine(Path.GetTempPath(), "ORIGINAL_" + calibration + ".bin"), Fixture.Inspector(), Fixture.TuningGuard);
    }
    [Fact]
    public void DefinitionsAreCompleteAndNaturallySorted()
    {
        Assert.Equal(14, TuningDefinition.Known.Count);
        Assert.Equal(12203, TuningDefinition.Known.Sum(d => d.Tables.Count));
        foreach (var d in TuningDefinition.Known)
        {
            Assert.Equal(d.Calibration switch
            {
                "L3ECEA000" => 492, "L3CGEE000" => 491,
                "L3M6EG000" or "L3M7EF000" => 921, "L3M7EH000" => 942, "L3P4EM000" => 952,
                "L38KEG000" or "L38KEH000" => 946, "L37JEF000" => 937,
                "L33XEH000" or "L35HEH000" or "L39SED000" or "L39SEE000" or "L39SEF000" => 931,
                _ => throw new InvalidOperationException("Add coverage for " + d.Calibration)
            }, d.Tables.Count);
            Assert.All(d.Tables, t => { Assert.Equal(t.Columns, t.X.Values.Length); Assert.Equal(t.Rows, t.Y.Values.Length); Assert.InRange(t.End, 0x8000, RomInspector.RomSize - 2); });
            foreach (var group in d.Tables.GroupBy(t => t.Category)) Assert.Equal(group.OrderBy(t => t.Name, NaturalOrder.Instance), group);
        }
        Assert.True(NaturalOrder.Instance.Compare("Map 2", "Map 10") < 0);
    }
    [Fact]
    public void BundledDefinitionsUseOneMapForEachReviewedPair()
    {
        foreach (var definition in TuningDefinition.Known)
        {
            int expected = definition.Calibration switch
            {
                "L3CGEE000" or "L3ECEA000" => 2,
                _ => 0
            };
            Assert.Equal(expected, definition.Tables.Count(t => t.FormerNames.Count == 2));
            Assert.DoesNotContain(definition.Tables, t => t.SharedStorageNames.Any());
        }
    }

    [Theory]
    [InlineData("L33XEH000", 0xA6E0, 0xA718, 0xA558, 0xA590, 0xD3E0, 0xD418)]
    [InlineData("L35HEH000", 0xA6E0, 0xA718, 0xA558, 0xA590, 0xD3E0, 0xD418)]
    [InlineData("L37JEF000", 0xA6DC, 0xA714, 0xA554, 0xA58C, 0xD3DC, 0xD414)]
    public void Gen1TransitionBanksAreIndependentlyEditable(string calibration, int app2, int app4,
        int app3, int app5, int limit2, int load3)
    {
        var doc = Open(calibration);
        var original = doc.Snapshot();
        using var temp = new TempFolder();
        var curves = new (string Name, int Address)[]
        {
            ("Closed Loop Open Loop APP Threshold 2", app2), ("Closed Loop Open Loop APP Threshold 4", app4),
            ("Closed Loop Open Loop APP Threshold 3", app3), ("Closed Loop Open Loop APP Threshold 5", app5),
            ("Closed Loop Load Limit 2", limit2), ("Closed Loop Open Loop Load Threshold 3", load3)
        };
        foreach (var (name, address) in curves)
        {
            var table = Assert.Single(doc.Definition.Tables, t => t.Name == name);
            Assert.Equal(address, table.Address);
            Assert.Equal(14, table.Count);
            doc.Apply(Enumerable.Range(0, 14).Select(i => new CellEdit(table, i, 1.25 + i)), "Independent curve");
            var path = Path.Combine(temp.Path, $"{address:X}.bin");
            doc.SaveNew(path);
            var saved = File.ReadAllBytes(path);
            Assert.True(original.AsSpan(0, address).SequenceEqual(saved.AsSpan(0, address)));
            Assert.True(original.AsSpan(address + 56).SequenceEqual(saved.AsSpan(address + 56)));
            for (int i = 0; i < 14; i++)
                Assert.Equal(1.25 + i, BinaryPrimitives.ReadSingleBigEndian(saved.AsSpan(address + 4 * i)));
            doc.Undo();
            Assert.Equal(original, doc.Snapshot());
        }
    }

    [Theory]
    [InlineData("L3CGEE000")]
    [InlineData("L3ECEA000")]
    public void Gen2SharedEnrichmentMapsUseOneRangePerPair(string calibration)
    {
        var doc = Open(calibration);
        CheckPair(doc, 0xD1970, "Enrichment Multiplier - Cold Start and Warmup", "Enrichment Multiplier - Supplemental");
        CheckPair(doc, 0xD11A8, "Supplemental Fuel Enrichment - Load Multiplier 1 - Alternate Mode", "Supplemental Fuel Enrichment - Load Multiplier 2");
    }

    private static void CheckPair(RomEditor doc, int address, string first, string second)
    {
        var before = doc.Snapshot();
        var table = Assert.Single(doc.Definition.Tables, t => t.Address == address);
        Assert.Equal(new[] { first, second }, table.FormerNames);
        Assert.StartsWith(table.SharedEditNotice, table.Description);
        Assert.DoesNotContain(doc.Definition.Tables, t => t.Name == first || t.Name == second);
        int count = address switch { 0xD1970 => 7, 0xD11A8 => 29, _ => 14 };
        Assert.Equal(address + 4 * count, table.End);
        doc.Apply(Enumerable.Range(0, count).Select(i => new CellEdit(table, i, 1.25 + i)), "Shared curve");
        var after = doc.Snapshot();
        Assert.True(before.AsSpan(0, address).SequenceEqual(after.AsSpan(0, address)));
        Assert.True(before.AsSpan(table.End).SequenceEqual(after.AsSpan(table.End)));
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(1.25 + i, doc.Read(table, i));
            Assert.Equal(1.25 + i, BinaryPrimitives.ReadSingleBigEndian(after.AsSpan(address + i * 4)));
            Assert.True(doc.CellChanged(table, i));
        }
        doc.Undo();
        Assert.Equal(before, doc.Snapshot());
    }

    [Fact]
    public void PreviousNamesCombineOnlyWithTheReviewedLayout()
    {
        using var source = typeof(TuningDefinition).Assembly.GetManifestResourceStream("SpeedLink.Core.Tuning.L3CGEE000.xml")!;
        var xml = System.Xml.Linq.XDocument.Load(source);
        var rom = xml.Root!.Element("rom")!;
        var first = rom.Elements("table").Single(t => string.Equals((string?)t.Attribute("storageaddress"), "0xd1970", StringComparison.OrdinalIgnoreCase));
        var second = new System.Xml.Linq.XElement(first);
        first.SetAttributeValue("name", "Enrichment Multiplier - Cold Start and Warmup");
        second.SetAttributeValue("name", "Enrichment Multiplier - Supplemental");
        first.SetElementValue("description", "Shares ROM storage with Enrichment Multiplier - Supplemental. Editing either table changes both. Original help.");
        rom.Add(second);
        TuningTable[] ReadPair()
        {
            using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString()));
            return TuningDefinition.Parse(buffer).Tables.Where(t => t.Address == 0xD1970).ToArray();
        }
        var combined = Assert.Single(ReadPair());
        Assert.Equal(combined.SharedEditNotice + " Original help.", combined.Description);
        var point = second.Element("table")!.Element("data")!;
        string original = point.Value;
        point.Value = "123456";
        var distinct = ReadPair();
        Assert.Equal(2, distinct.Length);
        Assert.All(distinct, t => { Assert.Empty(t.FormerNames); Assert.Single(t.SharedStorageNames); });
        point.Value = original;
        second.Element("scaling")!.SetAttributeValue("expression", "x*2");
        Assert.Equal(2, ReadPair().Length);
    }

    [Theory, MemberData(nameof(Profiles))]
    public void NumericEditIsLocalizedAtomicAndUndoRestoresExactBytes(string calibration)
    {
        var doc = Open(calibration); var table = doc.Definition.Tables.First(t => t.Kind == "1D" && t.Storage == "float");
        byte[] before = doc.Snapshot(); doc.Apply([new(table, 0, 1234.5)], "Scalar edit"); byte[] after = doc.Snapshot();
        Assert.True(doc.IsDirty); Assert.Equal(1234.5, doc.Read(table, 0), 4);
        Assert.All(Enumerable.Range(0, before.Length).Where(i => before[i] != after[i]), i => Assert.InRange(i, table.Address, table.End - 1));
        var bit = doc.Definition.Tables.First(t => t.Bit is not null);
        Assert.Throws<ArgumentException>(() => doc.Apply([new(table, 0, 2222), new(bit, 0, 2)], "Invalid transaction")); Assert.Equal(after, doc.Snapshot());
        doc.Undo(); Assert.Equal(before, doc.Snapshot()); Assert.False(doc.IsDirty); Assert.True(doc.CanRedo);
        doc.Redo(); Assert.Equal(after, doc.Snapshot()); doc.Undo(); doc.Apply([new(table, 0, 1500)], "New edit"); Assert.False(doc.CanRedo);
    }
    [Theory, MemberData(nameof(Profiles))]
    public void EveryDtcBitPreservesAllOtherBitsAndAliases(string calibration)
    {
        var doc = Open(calibration);
        foreach (var table in doc.Definition.Tables.Where(t => t.Bit is not null))
        {
            byte[] before = doc.Snapshot(); var original = Enumerable.Range(0, table.Count).Select(i => doc.Read(table, i)).ToArray(); doc.Apply(original.Select((v, i) => new CellEdit(table, i, 1 - v)), "Toggle all named bits"); byte[] after = doc.Snapshot();
            uint a = table.Width == 2 ? BinaryPrimitives.ReadUInt16BigEndian(before.AsSpan(table.Address, 2)) : before[table.Address];
            uint b = table.Width == 2 ? BinaryPrimitives.ReadUInt16BigEndian(after.AsSpan(table.Address, 2)) : after[table.Address];
            Assert.Equal(table.Bits.Aggregate(0u, (mask, bit) => mask | (1u << bit)), a ^ b);
            for (int i = 0; i < table.Count; i++) Assert.Equal(1 - original[i], doc.Read(table, i));
            Assert.Equal(before.AsSpan(0, table.Address).ToArray(), after.AsSpan(0, table.Address).ToArray());
            Assert.Equal(before.AsSpan(table.End).ToArray(), after.AsSpan(table.End).ToArray());
            foreach (var alias in doc.Definition.Tables.Where(t => t.Address == table.Address && t.Bit is not null))
                foreach (int i in Enumerable.Range(0, alias.Count).Where(i => !table.Bits.Contains(alias.Bits[i]))) Assert.False(doc.CellChanged(alias, i));
            doc.Reset(table, Enumerable.Range(0, table.Count), TuningBaseline.Original); Assert.Equal(before, doc.Snapshot());
        }
    }
    [Theory, MemberData(nameof(Profiles))]
    public void NamedStatesAndUnsignedScaledStorageAreEnforced(string calibration)
    {
        var doc = Open(calibration);
        foreach (var table in doc.Definition.Tables.Where(t => t.Kind == "Switch"))
        {
            foreach (var state in table.States) { doc.Apply([new(table, 0, state.Value)], "State"); Assert.Equal(state.Value, doc.Read(table, 0)); }
            Assert.Throws<ArgumentException>(() => doc.Apply([new(table, 0, 255)], "Invalid state"));
        }
        foreach (var table in doc.Definition.Tables.Where(t => !t.IsChoice && t.Storage != "float"))
        {
            double value = table.Decode(100); doc.Apply([new(table, 0, value)], "Scale"); Assert.Equal(value, doc.Read(table, 0), 8);
            Assert.Throws<ArgumentOutOfRangeException>(() => doc.Apply([new(table, 0, table.Decode(10000000000))], "Overflow"));
        }
    }
    [Theory, MemberData(nameof(Profiles))]
    public void SaveCreatesVerifiedCorrectedCopyAndPreservesOriginalAndHistory(string calibration)
    {
        using var folder = new TempFolder(); var profile = Fixture.Profiles.Single(p => p.Calibration == calibration);
        string source = Path.Combine(folder.Path, "original.bin"); var input = Fixture.Image(profile); File.WriteAllBytes(source, input);
        var doc = new RomEditor(input, source, Fixture.Inspector(), Fixture.TuningGuard); string noEdit = Path.Combine(folder.Path, "no-edit.bin"); doc.SaveNew(noEdit);
        Assert.Equal(input, File.ReadAllBytes(noEdit)); Assert.False(doc.IsDirty);
        var table = doc.Definition.Tables.First(t => t.Kind == "1D" && t.Storage == "float"); doc.Apply([new(table, 0, 1456)], "Change");
        var beforeSave = doc.Snapshot(); string edited = Path.Combine(folder.Path, "edited.bin"); doc.SaveNew(edited);
        var output = File.ReadAllBytes(edited); Assert.True(Fixture.Inspector().Inspect(output).ChecksumValid); Assert.Equal(input, File.ReadAllBytes(source)); Assert.False(doc.IsDirty);
        Assert.All(Enumerable.Range(0, output.Length).Where(i => beforeSave[i] != output[i]), i => Assert.InRange(i, profile.CorrectionAddress, profile.CorrectionAddress + 3));
        Assert.Throws<IOException>(() => doc.SaveNew(source)); Assert.Throws<IOException>(() => doc.SaveNew(edited));
        Assert.Equal(output, File.ReadAllBytes(edited)); Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.partial"));
        while (doc.CanUndo) doc.Undo(); Assert.Equal(input, doc.Snapshot());
    }
    [Theory, MemberData(nameof(Profiles))]
    public void SaveAlwaysRepairsChecksumEvenWithoutTableEdits(string calibration)
    {
        using var folder = new TempFolder(); var profile = Fixture.Profiles.Single(p => p.Calibration == calibration);
        var input = Fixture.Image(profile); input[profile.CorrectionAddress] ^= 0x01;
        string source = Path.Combine(folder.Path, "bad-checksum.bin"); File.WriteAllBytes(source, input);
        var inspector = Fixture.Inspector(); Assert.False(inspector.Inspect(input).ChecksumValid);
        var editor = new RomEditor(input, source, inspector, Fixture.TuningGuard);
        Assert.False(editor.IsDirty); string saved = Path.Combine(folder.Path, "saved.bin"); editor.SaveNew(saved);
        var output = File.ReadAllBytes(saved); Assert.True(inspector.Inspect(output).ChecksumValid);
        Assert.Equal(input, File.ReadAllBytes(source)); Assert.False(editor.IsDirty);
        Assert.All(Enumerable.Range(0, input.Length).Where(i => input[i] != output[i]), i => Assert.InRange(i, profile.CorrectionAddress, profile.CorrectionAddress + 3));
        Assert.Equal(output, new RomEditor(output, saved, inspector, Fixture.TuningGuard).Snapshot());
    }
    [Theory, MemberData(nameof(Profiles))]
    public void ClipboardInterpolationComparisonAndResetUsePhysicalAxes(string calibration)
    {
        var doc = Open(calibration); var table = doc.Definition.Tables.First(t => t.Kind == "3D" && t.Storage == "float");
        var before = doc.Snapshot(); int right = Math.Min(table.Columns - 1, 3), bottom = Math.Min(table.Rows - 1, 3);
        doc.Apply([new(table, 0, 10), new(table, right, 30), new(table, bottom * table.Columns, 50), new(table, bottom * table.Columns + right, 90)], "Corners");
        doc.Interpolate(table, 0, 0, right, bottom, "2D");
        double x = (table.X.Values[1] - table.X.Values[0]) / (table.X.Values[right] - table.X.Values[0]), y = (table.Y.Values[1] - table.Y.Values[0]) / (table.Y.Values[bottom] - table.Y.Values[0]);
        Assert.Equal((10 * (1 - x) + 30 * x) * (1 - y) + (50 * (1 - x) + 90 * x) * y, doc.Read(table, table.Columns + 1), 4);
        doc.Paste(table, 0, 0, "11\t12\r\n21\t22\r\n"); Assert.Equal(22, doc.Read(table, table.Columns + 1), 4);
        byte[] staged = doc.Snapshot(); Assert.Throws<InvalidDataException>(() => doc.Paste(table, 0, 0, "1\tNaN")); Assert.Equal(staged, doc.Snapshot());
        Assert.Throws<ArgumentException>(() => doc.Paste(table, table.Rows - 1, table.Columns - 1, "1\t2")); Assert.Equal(staged, doc.Snapshot());
        doc.LoadComparison(before, "comparison.bin"); Assert.True(doc.TableChanged(table, TuningBaseline.Comparison));
        doc.Reset(table, Enumerable.Range(0, table.Count), TuningBaseline.Comparison); Assert.Equal(before, doc.Snapshot());
        var wrong = (byte[])before.Clone(); wrong[doc.Definition.IdentityAddress] ^= 1; Assert.Throws<InvalidDataException>(() => doc.LoadComparison(wrong, "wrong.bin"));
    }
    [Fact]
    public void ProgramSignaturesCoverEveryKnownDefinition()
    {
        Assert.Equal(TuningDefinition.Known.Select(d => d.Calibration).Order(), TuningCodeGuard.Known.Select(s => s.Calibration).Order());
        foreach (var signature in TuningCodeGuard.Known)
            Assert.Equal(RomInspector.KnownProfiles.Single(p => p.Calibration == signature.Calibration).ChecksumStart, signature.CodeStart);
    }
    [Theory, MemberData(nameof(Profiles))]
    public void ProgramChangesWithValidIdentityBootAndChecksumAreRejected(string calibration)
    {
        var doc = Open(calibration); var profile = Fixture.Profiles.Single(p => p.Calibration == calibration);
        var patched = doc.Snapshot(); patched[0xF0000] ^= 1; patched = Fixture.Inspector().CorrectedCopy(patched);
        Assert.True(Fixture.Inspector().Inspect(patched).ProfileValid);
        Assert.Throws<InvalidDataException>(() => new RomEditor(patched, "patched.bin", Fixture.Inspector(), Fixture.TuningGuard));
        Assert.Throws<InvalidDataException>(() => doc.LoadComparison(patched, "patched.bin"));
        var table = doc.Definition.Tables.First(t => t.Kind == "1D" && t.Storage == "float");
        doc.Apply([new(table, 0, 8123)], "Allowed calibration edit");
        var reopened = new RomEditor(doc.Snapshot(), "edited.bin", Fixture.Inspector(), Fixture.TuningGuard);
        Assert.Equal(8123, reopened.Read(reopened.Definition.Tables.Single(t => t.Name == table.Name), 0));
    }
    [Fact]
    public void InvalidImagesAndUnencodableValuesAreRejectedWithoutMutation()
    {
        var doc = Open("L38KEH000"); var bytes = doc.Snapshot(); var invalid = (byte[])bytes.Clone(); invalid[0] ^= 1;
        Assert.Throws<InvalidDataException>(() => new RomEditor(invalid, "wrong-boot.bin", Fixture.Inspector()));
        Assert.Throws<InvalidDataException>(() => new RomEditor(bytes[..^1], "short.bin", Fixture.Inspector()));
        var scalar = doc.Definition.Tables.First(t => t.Kind == "1D" && t.Storage == "float");
        Assert.Throws<ArgumentException>(() => doc.Apply([new(scalar, 0, double.NaN)], "NaN"));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Apply([new(scalar, 0, double.MaxValue)], "Overflow"));
        var packed = doc.Definition.Tables.Single(t => t.Name == "Fuel Pressure High Limit Monitor Margin");
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Apply([new(packed, 0, -1)], "Negative packed threshold"));
        Assert.Equal(bytes, doc.Snapshot()); Assert.False(doc.CanUndo);
    }
    [Fact]
    public void XmlRejectsExternalEntitiesAndUnknownEncoding()
    {
        using var dtd = new MemoryStream(Encoding.UTF8.GetBytes("<!DOCTYPE roms [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><roms>&x;</roms>"));
        Assert.Throws<System.Xml.XmlException>(() => TuningDefinition.Parse(dtd));
        using var xml = new MemoryStream(Encoding.UTF8.GetBytes("<roms><rom><romid/><table type='Executable'/></rom></roms>"));
        Assert.Throws<InvalidDataException>(() => TuningDefinition.Parse(xml));
        Assert.Throws<InvalidDataException>(() => RomEditor.ParseClipboard("1\t2\n3"));
    }
    [Theory, MemberData(nameof(Profiles))]
    public void AxisCopyExcelCopyAndSmoothingStayOnTheSelection(string calibration)
    {
        var doc = Open(calibration);
        var table = doc.Definition.Tables.First(t => t.Kind == "3D" && t.Storage == "float" && t.Columns > 4 && t.Rows > 4);
        string number(double value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        string axes = RomEditor.FormatAxesClipboard(table);
        var axisRows = axes.Split('\n');
        Assert.Equal(table.Y.Name + " / " + table.X.Name, axisRows[0].Split('\t')[0]);
        Assert.Equal(table.X.Values.Select(number), axisRows[0].Split('\t').Skip(1));
        Assert.Equal(table.Y.Values.Select(number), axisRows.Skip(1));
        int right = 3, bottom = 3;
        doc.Apply([new(table, 0, 10), new(table, right, 30), new(table, bottom * table.Columns, 50), new(table, bottom * table.Columns + right, 90),
            new(table, table.Columns + 1, 7), new(table, 4, 123)], "Corners");
        string excel = doc.FormatExcelClipboard(table, 0, 0, right, bottom);
        var excelRows = excel.Split('\n');
        Assert.Equal(5, excelRows.Length);
        Assert.Equal(number(table.X.Values[0]), excelRows[0].Split('\t')[1]);
        Assert.Equal(number(table.Y.Values[0]), excelRows[1].Split('\t')[0]);
        Assert.Equal(number(doc.Read(table, 0)), excelRows[1].Split('\t')[1]);
        Assert.Throws<InvalidDataException>(() => RomEditor.ParseClipboard(excel));
        Assert.Throws<InvalidDataException>(() => doc.Paste(table, 0, 0, excel));
        doc.Paste(table, 0, 0, "11\t12\t13\t14\n21\t22\t23\t24\n31\t32\t33\t34\n41\t42\t43\t44");
        Assert.Equal(44, doc.Read(table, 3 * table.Columns + 3), 4);
        doc.Apply([new(table, 0, 10), new(table, right, 30), new(table, bottom * table.Columns, 50), new(table, bottom * table.Columns + right, 90),
            new(table, table.Columns + 1, 7), new(table, 4, 123)], "Corners");
        double outside = doc.Read(table, 4);
        double topLeft = doc.Read(table, 0), topRight = doc.Read(table, right), bottomLeft = doc.Read(table, bottom * table.Columns), bottomRight = doc.Read(table, bottom * table.Columns + right);
        double x = (table.X.Values[1] - table.X.Values[0]) / (table.X.Values[right] - table.X.Values[0]);
        double y = (table.Y.Values[1] - table.Y.Values[0]) / (table.Y.Values[bottom] - table.Y.Values[0]);
        double linear = (topLeft * (1 - x) + topRight * x) * (1 - y) + (bottomLeft * (1 - x) + bottomRight * x) * y;
        doc.Interpolate(table, 0, 0, right, bottom, "2D");
        Assert.Equal(linear, doc.Read(table, table.Columns + 1), 4);
        Assert.Equal(outside, doc.Read(table, 4), 4);
        doc.Undo();
        static double Ease(double t) => (1 - Math.Cos(Math.PI * t)) / 2;
        double sx = Ease(x), sy = Ease(y);
        double smoothed = (topLeft * (1 - sx) + topRight * sx) * (1 - sy) + (bottomLeft * (1 - sx) + bottomRight * sx) * sy;
        doc.Interpolate(table, 0, 0, right, bottom, "Smooth 2D");
        Assert.Equal(topLeft, doc.Read(table, 0), 4);
        Assert.Equal(topRight, doc.Read(table, right), 4);
        Assert.Equal(bottomRight, doc.Read(table, bottom * table.Columns + right), 4);
        Assert.Equal(smoothed, doc.Read(table, table.Columns + 1), 4);
        Assert.NotEqual(linear, doc.Read(table, table.Columns + 1), 4);
        Assert.Equal(outside, doc.Read(table, 4), 4);
        var curve = doc.Definition.Tables.First(t => t.Name.StartsWith("MAF Calibration", StringComparison.Ordinal) && t.Columns > 100);
        string curveAxes = RomEditor.FormatAxesClipboard(curve);
        Assert.Equal(curve.X.Name, curveAxes.Split('\n')[0]);
        Assert.Equal(curve.X.Values.Length + 1, curveAxes.Split('\n').Length);
        string curveExcel = doc.FormatExcelCurveClipboard(curve, [0, 2]);
        Assert.StartsWith(curve.X.Name + "\t" + curve.Units, curveExcel);
        Assert.Equal(3, curveExcel.Split('\n').Length);
        Assert.Throws<InvalidDataException>(() => RomEditor.ParseClipboard(curveExcel));
        doc.Apply([new(curve, 0, 10), new(curve, 3, 80), new(curve, 1, 11), new(curve, 8, 99)], "Curve ends");
        double curveOutside = doc.Read(curve, 8);
        double curveX = (curve.X.Values[1] - curve.X.Values[0]) / (curve.X.Values[3] - curve.X.Values[0]);
        doc.Interpolate(curve, 0, 0, 3, 0, "Horizontal");
        double linearCurve = doc.Read(curve, 0) * (1 - curveX) + doc.Read(curve, 3) * curveX;
        Assert.Equal(linearCurve, doc.Read(curve, 1), 5);
        doc.Undo();
        doc.Interpolate(curve, 0, 0, 3, 0, "Smooth Horizontal");
        double smoothedCurve = doc.Read(curve, 0) * (1 - Ease(curveX)) + doc.Read(curve, 3) * Ease(curveX);
        Assert.Equal(smoothedCurve, doc.Read(curve, 1), 5);
        Assert.NotEqual(linearCurve, doc.Read(curve, 1), 3);
        Assert.Equal(curveOutside, doc.Read(curve, 8), 4);
    }
}
