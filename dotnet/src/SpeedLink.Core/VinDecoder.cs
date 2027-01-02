using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace SpeedLink.Core;

/// <summary>
/// Local vPIC decode for make, model, year, and engine.
/// The match order follows the November 2026 <c>spvindecode</c> procedure: pattern keys, engine-model patterns,
/// formula patterns, model-to-make, conversions, and vehicle-spec rows. WMIYearValidChars is not used.
/// The VIN descriptor is taken from the VIN itself.
/// </summary>
public sealed class VinDecoder : IDisposable
{
    const int MakeElement = 26;
    const int ModelElement = 28;
    const int ModelYearElement = 29;
    const int VehicleTypeElement = 39;
    const int EngineModelElement = 18;
    static readonly HashSet<int> ExcludedElements = [26, 27, 29, 39];
    static readonly HashSet<int> ExemptElements = [121, 129, 150, 154, 155, 114, 169, 186];
    static readonly HashSet<int> SpecExtraElements = [1, 114, 121, 129, 150, 154, 155, 169, 186];
    static readonly ConcurrentDictionary<string, Regex> Patterns = new(StringComparer.Ordinal);

    readonly SqliteConnection connection;
    readonly Dictionary<int, ElementInfo> elements;
    readonly Dictionary<string, Dictionary<string, string>> lookups;
    readonly List<Conversion> conversions;
    readonly DateTime now;
    readonly int yearLimit;

    VinDecoder(SqliteConnection connection)
    {
        this.connection = connection;
        elements = LoadElements(connection);
        lookups = LoadLookups(connection);
        conversions = LoadConversions(connection);
        now = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        yearLimit = now.Year + 2;
    }

    public static VinDecoder Open(string path)
    {
        VinCatalog.EnsureNative();
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
        }.ToString());
        connection.Open();
        return new VinDecoder(connection);
    }

    public void Dispose() => connection.Dispose();

    public VinDecode Decode(string vin)
    {
        vin = vin.Trim().ToUpperInvariant();
        if (vin.Length != 17) return VinDecode.NotDecoded(vin);
        string wmi = WmiOf(vin);
        if (LoadWmi(wmi) is not WmiRow row || row.Published is null || row.Published > now)
            return VinDecode.NotDecoded(vin);
        bool car = IsCar(row.VehicleType, row.TruckType);
        string digit = VinCheckDigit.Compute(vin, car);
        bool exception = HasCheckException(vin);
        bool checkOk = digit == vin[8].ToString() || exception;
        var passes = new List<int?>();
        if (DescriptorYear(DescriptorOf(vin)) is int described && described >= 1980 && described <= yearLimit)
            passes.Add(described);
        else
        {
            if (ModelYearRaw(vin, row.VehicleType, row.TruckType, yearLimit) is not ModelYear raw)
                passes.Add(null);
            else if (!raw.Conclusive)
            {
                passes.Add(raw.Year);
                passes.Add(raw.Year - 30);
            }
            else
            {
                int chosen = raw.Year;
                int? alt = raw.Year >= 1980 && raw.Year <= yearLimit - 30 ? raw.Year + 30
                    : raw.Year >= 1980 + 30 && raw.Year <= yearLimit ? raw.Year - 30
                    : null;
                if (alt is int other && other != raw.Year && SchemaCount(wmi, raw.Year) == 0 && SchemaCount(wmi, other) > 0)
                    chosen = other;
                passes.Add(chosen);
            }
        }

        (int Weight, int Year) bestScore = default;
        List<Item>? bestItems = null;
        int? bestYear = null;
        bool haveBest = false;
        foreach (int? year in passes)
        {
            List<Item> items = Pass(vin, wmi, row.VehicleType, year);
            var score = Score(items, year);
            if (!haveBest || score.Weight > bestScore.Weight || (score.Weight == bestScore.Weight && score.Year > bestScore.Year))
            {
                haveBest = true;
                bestScore = score;
                bestItems = items;
                bestYear = year;
            }
        }
        bestItems ??= [];
        var fields = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (Item item in bestItems)
        {
            if (item.Value is null) continue;
            string name = elements.TryGetValue(item.Element, out ElementInfo? info) ? info.Name : item.Element.ToString(CultureInfo.InvariantCulture);
            if (!fields.TryGetValue(name, out List<string>? values))
                fields[name] = values = [];
            values.Add(item.Value);
        }
        string? make = First(fields, "Make");
        return new VinDecode(
            vin,
            checkOk,
            !string.IsNullOrWhiteSpace(make),
            bestYear,
            make,
            First(fields, "Model"),
            EngineText(fields),
            First(fields, "Drive Type"),
            First(fields, "Displacement (L)"),
            First(fields, "Turbo"),
            First(fields, "Engine Brake (hp) From"),
            First(fields, "Other Engine Info"),
            First(fields, "Fuel Type - Primary"),
            First(fields, "Engine Number of Cylinders"),
            First(fields, "Engine Configuration"));
    }

    List<Item> Pass(string vin, string wmi, int? vehicleType, int? year)
    {
        string varKeys = vin.Length > 3 ? vin[3..Math.Min(8, vin.Length)] : "";
        if (vin.Length > 9) varKeys += "|" + vin[9..Math.Min(17, vin.Length)];
        var items = new List<Item>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT p.id, upper(p.keys), p.elementid, p.attributeid, p.vinschemaid,
                       p.createdon, p.updatedon, wvs.yearfrom
                FROM pattern p
                JOIN vinschema vs ON vs.id = p.vinschemaid
                JOIN wmi_vinschema wvs ON wvs.vinschemaid = vs.id
                JOIN wmi w ON w.id = wvs.wmiid
                JOIN element e ON e.id = p.elementid
                WHERE w.wmi = $wmi
                  AND ($year IS NULL OR $year BETWEEN wvs.yearfrom AND IFNULL(wvs.yearto, 2999))
                  AND IFNULL(vs.tobeqced, 0) = 0
                  AND e.decode IS NOT NULL
                  AND IFNULL(e.isprivate, 0) = 0
                  AND p.elementid NOT IN (26, 27, 29, 39)
                ORDER BY p.id
                """;
            command.Parameters.AddWithValue("$wmi", wmi);
            command.Parameters.AddWithValue("$year", year.HasValue ? year.Value : DBNull.Value);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                string keys = reader.IsDBNull(1) ? "" : reader.GetString(1);
                if (!KeysMatch(varKeys, keys)) continue;
                items.Add(new Item
                {
                    Element = reader.GetInt32(2),
                    Attribute = reader.IsDBNull(3) ? null : reader.GetString(3),
                    Keys = keys,
                    Priority = reader.IsDBNull(7) ? 0 : reader.GetInt32(7),
                    Created = ParseTimestamp(Coalesce(reader, 6, 5)),
                    Pattern = reader.GetInt64(0),
                    Schema = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    Order = items.Count,
                });
            }
        }

        Item? engine = items.Where(item => item.Element == EngineModelElement)
            .OrderByDescending(item => item.Priority)
            .ThenBy(item => CreatedSortKey(item.Created))
            .ThenByDescending(item => item.Order)
            .FirstOrDefault();
        if (engine is not null)
        {
            string modelName = (engine.Attribute ?? "").Trim().ToLowerInvariant();
            long? engineModelId = FindEngineModel(modelName);
            if (engineModelId is long modelId)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT elementid, attributeid, createdon, updatedon FROM enginemodelpattern WHERE enginemodelid = $id";
                command.Parameters.AddWithValue("$id", modelId);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    items.Add(new Item
                    {
                        Element = reader.GetInt32(0),
                        Attribute = reader.IsDBNull(1) ? null : reader.GetString(1),
                        Keys = engine.Keys,
                        Priority = 50,
                        Created = ParseTimestamp(Coalesce(reader, 3, 2)),
                        Pattern = engine.Pattern,
                        Schema = engine.Schema,
                        Order = items.Count,
                    });
                }
            }
        }

        items.Add(new Item
        {
            Element = VehicleTypeElement,
            Attribute = vehicleType?.ToString(CultureInfo.InvariantCulture),
            Keys = wmi,
            Priority = 100,
            Order = items.Count,
        });
        if (year is int modelYear)
        {
            items.Add(new Item
            {
                Element = ModelYearElement,
                Attribute = modelYear.ToString(CultureInfo.InvariantCulture),
                Value = modelYear.ToString(CultureInfo.InvariantCulture),
                Keys = "",
                Priority = 100,
                Order = items.Count,
            });
        }

        string shaped = FormulaKeys(varKeys);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT p.id, p.keys, p.elementid, p.attributeid, p.vinschemaid, p.createdon, p.updatedon
                FROM pattern p
                JOIN element e ON e.id = p.elementid
                JOIN wmi_vinschema wvs ON wvs.vinschemaid = p.vinschemaid
                JOIN wmi w ON w.id = wvs.wmiid
                WHERE w.wmi = $wmi
                  AND ($year IS NULL OR $year BETWEEN wvs.yearfrom AND IFNULL(wvs.yearto, 2999))
                  AND instr(p.keys, '#') > 0
                  AND p.elementid NOT IN (26, 27, 29, 39)
                """;
            command.Parameters.AddWithValue("$wmi", wmi);
            command.Parameters.AddWithValue("$year", year.HasValue ? year.Value : DBNull.Value);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                string keys = reader.IsDBNull(1) ? "" : reader.GetString(1);
                if (!KeysMatch(shaped, keys)) continue;
                items.Add(new Item
                {
                    Element = reader.GetInt32(2),
                    Attribute = reader.IsDBNull(3) ? null : reader.GetString(3),
                    Value = FormulaSlice(varKeys, keys),
                    Keys = keys,
                    Priority = 100,
                    Created = ParseTimestamp(Coalesce(reader, 6, 5)),
                    Pattern = reader.GetInt64(0),
                    Schema = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    Order = items.Count,
                });
            }
        }

        var best = new Dictionary<int, (Item Item, int Index)>();
        for (int index = 0; index < items.Count; index++)
        {
            Item item = items[index];
            if (ExemptElements.Contains(item.Element) || ExcludedElements.Contains(item.Element)) continue;
            if (!best.TryGetValue(item.Element, out var current) || Better(item, index, current.Item, current.Index))
                best[item.Element] = (item, index);
        }
        items = items.Where((item, index) => ExemptElements.Contains(item.Element) || ExcludedElements.Contains(item.Element) ||
            (best.TryGetValue(item.Element, out var winner) && winner.Index == index)).ToList();

        Item? modelItem = items.FirstOrDefault(item => item.Element == ModelElement);
        if (modelItem is not null && IsDigits(modelItem.Attribute))
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT mk.id, mk.name FROM make_model mm
                JOIN make mk ON mk.id = mm.makeid
                WHERE mm.modelid = $model
                ORDER BY mm.id
                """;
            command.Parameters.AddWithValue("$model", int.Parse(modelItem.Attribute!, CultureInfo.InvariantCulture));
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                items.Add(new Item
                {
                    Element = MakeElement,
                    Attribute = reader.GetInt64(0).ToString(CultureInfo.InvariantCulture),
                    Value = reader.GetString(1).ToUpperInvariant(),
                    Keys = modelItem.Keys,
                    Priority = 1000,
                    Pattern = modelItem.Pattern,
                    Schema = modelItem.Schema,
                    Order = items.Count,
                });
            }
        }
        else
        {
            var makes = new List<(long Id, string Name)>();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT DISTINCT t.id, t.name FROM wmi w
                JOIN wmi_make wm ON wm.wmiid = w.id
                JOIN make t ON t.id = wm.makeid
                WHERE w.wmi = $wmi
                ORDER BY t.id
                """;
            command.Parameters.AddWithValue("$wmi", wmi);
            using var reader = command.ExecuteReader();
            while (reader.Read()) makes.Add((reader.GetInt64(0), reader.GetString(1)));
            if (makes.Count == 1)
            {
                items.Add(new Item
                {
                    Element = MakeElement,
                    Attribute = makes[0].Id.ToString(CultureInfo.InvariantCulture),
                    Value = makes[0].Name.ToUpperInvariant(),
                    Keys = wmi,
                    Priority = -100,
                    Order = items.Count,
                });
            }
        }

        ApplyConversions(items);
        ApplyVehicleSpecs(items, wmi, year, modelItem?.Attribute, vehicleType);
        Resolve(items);
        ApplyDefaults(items, vehicleType);
        Resolve(items);
        return items;
    }

    void ApplyConversions(List<Item> items)
    {
        var present = new HashSet<int>(items.Select(item => item.Element));
        var rows = new List<(Item Item, Conversion Conversion)>();
        foreach (Item item in items)
        {
            foreach (Conversion conversion in conversions)
            {
                if (conversion.FromElement == item.Element) rows.Add((item, conversion));
            }
        }
        rows.Sort(static (left, right) =>
        {
            int priority = right.Item.Priority.CompareTo(left.Item.Priority);
            if (priority != 0) return priority;
            int created = CreatedSortKey(left.Item.Created).CompareTo(CreatedSortKey(right.Item.Created));
            return created != 0 ? created : left.Conversion.Id.CompareTo(right.Conversion.Id);
        });
        foreach ((Item item, Conversion conversion) in rows)
        {
            if (present.Contains(conversion.ToElement)) continue;
            string? result = EvaluateFormula(conversion.Formula, item.Attribute ?? "");
            if (result is null) continue;
            present.Add(conversion.ToElement);
            items.Add(new Item
            {
                Element = conversion.ToElement,
                Attribute = result,
                Value = result,
                Keys = item.Keys,
                Priority = 100,
                Pattern = item.Pattern,
                Schema = item.Schema,
                Order = items.Count,
            });
        }
    }

    void ApplyVehicleSpecs(List<Item> items, string wmi, int? year, string? modelId, int? vehicleType)
    {
        if (year is null || vehicleType is null || !IsDigits(modelId)) return;
        var candidates = new List<long>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT DISTINCT sp.id
                FROM vehiclespecschema s
                JOIN vspecschemapattern sp ON sp.schemaid = s.id
                JOIN vehiclespecpattern p ON p.vspecschemapatternid = sp.id
                JOIN vehiclespecschema_model vssm ON vssm.vehiclespecschemaid = s.id
                LEFT JOIN vehiclespecschema_year vssy ON vssy.vehiclespecschemaid = s.id
                JOIN wmi_make wm ON wm.makeid = s.makeid
                JOIN wmi w ON w.id = wm.wmiid
                WHERE w.wmi = $wmi AND s.vehicletypeid = $type AND vssm.modelid = $model
                  AND (vssy.year = $year OR vssy.id IS NULL) AND p.iskey = 1
                  AND IFNULL(s.tobeqced, 0) = 0
                """;
            command.Parameters.AddWithValue("$wmi", wmi);
            command.Parameters.AddWithValue("$type", vehicleType.Value);
            command.Parameters.AddWithValue("$model", int.Parse(modelId!, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$year", year.Value);
            using var reader = command.ExecuteReader();
            while (reader.Read()) candidates.Add(reader.GetInt64(0));
        }
        var byElement = new Dictionary<int, List<Item>>();
        foreach (Item item in items)
        {
            if (!byElement.TryGetValue(item.Element, out List<Item>? list))
                byElement[item.Element] = list = [];
            list.Add(item);
        }
        var kept = new List<long>();
        foreach (long schemaPattern in candidates)
        {
            var keys = new List<(int Element, string? Attribute)>();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT elementid, attributeid FROM vehiclespecpattern WHERE vspecschemapatternid = $id AND iskey = 1";
            command.Parameters.AddWithValue("$id", schemaPattern);
            using var reader = command.ExecuteReader();
            while (reader.Read()) keys.Add((reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
            var matched = new HashSet<Item>();
            bool ok = true;
            foreach ((int element, string? attribute) in keys)
            {
                Item? hit = null;
                if (byElement.TryGetValue(element, out List<Item>? list))
                {
                    foreach (Item item in list)
                    {
                        if (string.Equals(item.Attribute ?? "", attribute ?? "", StringComparison.OrdinalIgnoreCase))
                        {
                            hit = item;
                            break;
                        }
                    }
                }
                if (hit is null)
                {
                    ok = false;
                    break;
                }
                matched.Add(hit);
            }
            if (ok && keys.Count == matched.Count) kept.Add(schemaPattern);
        }

        var present = new HashSet<int>(items.Select(item => item.Element));
        var added = new Dictionary<int, (DateTime Stamp, string? Attribute, long SchemaPattern, DateTime? Created)>();
        foreach (long schemaPattern in kept)
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT elementid, attributeid, createdon, updatedon FROM vehiclespecpattern
                WHERE vspecschemapatternid = $id AND iskey = 0
                """;
            command.Parameters.AddWithValue("$id", schemaPattern);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                int element = reader.GetInt32(0);
                if (present.Contains(element) && !SpecExtraElements.Contains(element)) continue;
                DateTime? created = ParseTimestamp(Coalesce(reader, 3, 2));
                DateTime stamp = created ?? DateTime.MinValue;
                if (added.TryGetValue(element, out var current) && current.Stamp >= stamp) continue;
                added[element] = (stamp, reader.IsDBNull(1) ? null : reader.GetString(1), schemaPattern, created);
            }
        }
        foreach ((int element, var row) in added)
        {
            items.Add(new Item
            {
                Element = element,
                Attribute = row.Attribute,
                Keys = "",
                Priority = -100,
                Created = row.Created,
                Pattern = row.SchemaPattern,
                Order = items.Count,
            });
        }
    }

    void ApplyDefaults(List<Item> items, int? vehicleType)
    {
        if (vehicleType is null) return;
        var present = new HashSet<int>(items.Select(item => item.Element));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT elementid, defaultvalue, createdon, updatedon FROM defaultvalue WHERE vehicletypeid = $type";
        command.Parameters.AddWithValue("$type", vehicleType.Value);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            int element = reader.GetInt32(0);
            if (present.Contains(element) || reader.IsDBNull(1)) continue;
            string value = reader.GetString(1);
            elements.TryGetValue(element, out ElementInfo? info);
            string? resolved = info?.DataType == "lookup" && value == "0" ? "Not Applicable" : null;
            items.Add(new Item
            {
                Element = element,
                Attribute = value,
                Value = resolved,
                Keys = "",
                Priority = 10,
                Created = ParseTimestamp(Coalesce(reader, 3, 2)),
                Order = items.Count,
            });
        }
    }

    void Resolve(List<Item> items)
    {
        foreach (Item item in items)
        {
            if (item.Value is not null) continue;
            item.Value = Lookup(item.Element, item.Attribute);
        }
    }

    string? Lookup(int elementId, string? attribute)
    {
        if (string.IsNullOrEmpty(attribute) || !elements.TryGetValue(elementId, out ElementInfo? element) || string.IsNullOrEmpty(element.Lookup))
            return attribute;
        if (element.Lookup == "Model" && IsDigits(attribute))
            return Scalar("SELECT name FROM model WHERE id = $id", long.Parse(attribute, CultureInfo.InvariantCulture)) ?? attribute;
        if (element.Lookup == "Make" && IsDigits(attribute))
            return Scalar("SELECT name FROM make WHERE id = $id", long.Parse(attribute, CultureInfo.InvariantCulture)) ?? attribute;
        return lookups.TryGetValue(element.Lookup.ToLowerInvariant(), out Dictionary<string, string>? table) && table.TryGetValue(attribute, out string? name)
            ? name
            : attribute;
    }

    string? Scalar(string sql, long id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id);
        object? value = command.ExecuteScalar();
        return value is string text ? text : null;
    }

    WmiRow? LoadWmi(string wmi)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vehicletypeid, trucktypeid, publicavailabilitydate FROM wmi WHERE wmi = $wmi";
        command.Parameters.AddWithValue("$wmi", wmi);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return new WmiRow(
            reader.GetInt64(0),
            reader.IsDBNull(1) ? null : reader.GetInt32(1),
            reader.IsDBNull(2) ? null : reader.GetInt32(2),
            reader.IsDBNull(3) ? null : ParseTimestamp(reader.GetString(3)));
    }

    bool HasCheckException(string vin)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM vinexception WHERE vin = $vin AND checkdigit = 1";
        command.Parameters.AddWithValue("$vin", vin);
        return command.ExecuteScalar() is not null;
    }

    int? DescriptorYear(string descriptor)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT modelyear FROM vindescriptor WHERE descriptor = $descriptor";
        command.Parameters.AddWithValue("$descriptor", descriptor);
        object? value = command.ExecuteScalar();
        return value is long year ? (int)year : value is int year32 ? year32 : null;
    }

    int SchemaCount(string wmi, int year)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM vinschema vs
            JOIN wmi_vinschema wvs ON vs.id = wvs.vinschemaid
            JOIN wmi w ON w.id = wvs.wmiid
            WHERE w.wmi = $wmi AND $year BETWEEN wvs.yearfrom AND IFNULL(wvs.yearto, 2999)
            """;
        command.Parameters.AddWithValue("$wmi", wmi);
        command.Parameters.AddWithValue("$year", year);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    long? FindEngineModel(string name)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM enginemodel WHERE lower(trim(name)) = $name ORDER BY id LIMIT 1";
        command.Parameters.AddWithValue("$name", name);
        object? value = command.ExecuteScalar();
        return value is long id ? id : value is int id32 ? id32 : null;
    }

    static (int Weight, int Year) Score(List<Item> items, int? year)
    {
        var seen = new HashSet<int>();
        foreach (Item item in items)
        {
            if (!string.IsNullOrEmpty(item.Value)) seen.Add(item.Element);
        }
        return (seen.Count, year ?? 0);
    }

    static bool Better(Item candidate, int candidateIndex, Item current, int currentIndex)
    {
        if (candidate.Priority != current.Priority) return candidate.Priority > current.Priority;
        int created = CreatedSortKey(candidate.Created).CompareTo(CreatedSortKey(current.Created));
        if (created != 0) return created < 0;
        int literal = LiteralLength(candidate.Keys).CompareTo(LiteralLength(current.Keys));
        if (literal != 0) return literal < 0;
        int keys = string.CompareOrdinal(candidate.Keys.Replace("[", "", StringComparison.Ordinal).Replace("]", "", StringComparison.Ordinal),
            current.Keys.Replace("[", "", StringComparison.Ordinal).Replace("]", "", StringComparison.Ordinal));
        if (keys != 0) return keys < 0;
        return candidateIndex < currentIndex;
    }

    static long CreatedSortKey(DateTime? created) => created is null ? long.MinValue : -created.Value.Ticks;

    static int LiteralLength(string keys) => keys.Replace("*", "", StringComparison.Ordinal).Length;

    static string? EngineText(Dictionary<string, List<string>> fields)
    {
        if (fields.TryGetValue("Other Engine Info", out List<string>? other))
        {
            string? note = other.FirstOrDefault(value => !string.IsNullOrEmpty(value) && value != "Not Applicable");
            if (!string.IsNullOrEmpty(note)) return note;
        }
        string? displacement = First(fields, "Displacement (L)");
        string? turbo = First(fields, "Turbo");
        string? horsepower = First(fields, "Engine Brake (hp) From");
        string head = "";
        if (!string.IsNullOrEmpty(displacement))
        {
            head = double.TryParse(displacement, NumberStyles.Float, CultureInfo.InvariantCulture, out double liters)
                ? liters.ToString("0.0", CultureInfo.InvariantCulture) + "L"
                : displacement + "L";
        }
        var qualifiers = new List<string>();
        if (turbo is not null && turbo.Equals("yes", StringComparison.OrdinalIgnoreCase)) qualifiers.Add("turbo");
        if (!string.IsNullOrEmpty(horsepower))
        {
            string rendered = horsepower;
            if (double.TryParse(horsepower, NumberStyles.Float, CultureInfo.InvariantCulture, out double hp))
                rendered = hp == Math.Truncate(hp)
                    ? ((long)hp).ToString(CultureInfo.InvariantCulture)
                    : hp.ToString(CultureInfo.InvariantCulture);
            qualifiers.Add(rendered + " hp");
        }
        if (head.Length > 0 && qualifiers.Count > 0) return head + " " + string.Join(", ", qualifiers);
        if (head.Length > 0) return head;
        return qualifiers.Count == 0 ? null : string.Join(", ", qualifiers);
    }

    static string? First(Dictionary<string, List<string>> fields, string name) =>
        fields.TryGetValue(name, out List<string>? values) ? values.FirstOrDefault(value => !string.IsNullOrEmpty(value)) : null;

    static string? EvaluateFormula(string formula, string value)
    {
        string expr = formula.Replace("#x#", value, StringComparison.Ordinal).Trim();
        foreach (char ch in expr)
        {
            if (ch is not (>= '0' and <= '9' or '.' or '+' or '-' or '*' or '/' or '(' or ')' or ' ' or 'e' or 'E'))
                return null;
        }
        try
        {
            int index = 0;
            decimal number = ParseExpression(expr, ref index);
            Skip(expr, ref index);
            if (index != expr.Length) return null;
            if (number == decimal.Truncate(number))
                return decimal.Truncate(number).ToString(CultureInfo.InvariantCulture);
            string text = number.ToString(CultureInfo.InvariantCulture);
            if (text.Contains('.', StringComparison.Ordinal))
                text = text.TrimEnd('0').TrimEnd('.');
            return text;
        }
        catch (Exception error) when (error is OverflowException or DivideByZeroException or FormatException or InvalidDataException)
        {
            return null;
        }
    }

    static decimal ParseExpression(string text, ref int index)
    {
        decimal value = ParseTerm(text, ref index);
        while (true)
        {
            Skip(text, ref index);
            if (index >= text.Length || text[index] is not ('+' or '-')) return value;
            char op = text[index++];
            decimal right = ParseTerm(text, ref index);
            value = op == '+' ? value + right : value - right;
        }
    }

    static decimal ParseTerm(string text, ref int index)
    {
        decimal value = ParseFactor(text, ref index);
        while (true)
        {
            Skip(text, ref index);
            if (index >= text.Length || text[index] is not ('*' or '/')) return value;
            char op = text[index++];
            decimal right = ParseFactor(text, ref index);
            value = op == '*' ? value * right : value / right;
        }
    }

    static decimal ParseFactor(string text, ref int index)
    {
        Skip(text, ref index);
        if (index >= text.Length) throw new FormatException();
        if (text[index] == '+')
        {
            index++;
            return ParseFactor(text, ref index);
        }
        if (text[index] == '-')
        {
            index++;
            return -ParseFactor(text, ref index);
        }
        if (text[index] == '(')
        {
            index++;
            decimal value = ParseExpression(text, ref index);
            Skip(text, ref index);
            if (index >= text.Length || text[index] != ')') throw new FormatException();
            index++;
            return value;
        }
        return ParseNumber(text, ref index);
    }

    static decimal ParseNumber(string text, ref int index)
    {
        int start = index;
        while (index < text.Length && text[index] is >= '0' and <= '9') index++;
        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && text[index] is >= '0' and <= '9') index++;
        }
        if (index < text.Length && text[index] is 'e' or 'E')
        {
            int mark = index++;
            if (index < text.Length && text[index] is '+' or '-') index++;
            int digits = index;
            while (index < text.Length && text[index] is >= '0' and <= '9') index++;
            if (index == digits)
            {
                index = mark;
            }
        }
        if (index == start || (text[start] == '.' && index == start + 1)) throw new FormatException();
        return decimal.Parse(text[start..index], NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    static void Skip(string text, ref int index)
    {
        while (index < text.Length && text[index] == ' ') index++;
    }

    static bool KeysMatch(string varKeys, string keys)
    {
        if (keys.Contains('[', StringComparison.Ordinal))
            return Compiled("^" + SqlWild(keys) + ".*").IsMatch(varKeys);
        return Compiled("^" + LikeBody(keys.Replace('*', '_') + "%") + "$").IsMatch(varKeys);
    }

    static string SqlWild(string pattern)
    {
        var body = new System.Text.StringBuilder();
        foreach (char ch in pattern)
        {
            if (ch == '*') body.Append('.');
            else if (ch is '[' or ']') body.Append(ch);
            else if (ch == '|') body.Append("\\|");
            else if ("\\.^$+?{}()".Contains(ch))
            {
                body.Append('\\');
                body.Append(ch);
            }
            else body.Append(ch);
        }
        return body.ToString().Replace("1-A", "1A", StringComparison.Ordinal);
    }

    static string LikeBody(string pattern)
    {
        var body = new System.Text.StringBuilder();
        foreach (char ch in pattern)
        {
            if (ch == '%') body.Append(".*");
            else if (ch == '_') body.Append('.');
            else body.Append(Regex.Escape(ch.ToString()));
        }
        return body.ToString();
    }

    static Regex Compiled(string pattern) => Patterns.GetOrAdd(pattern, static value =>
    {
        try
        {
            return new Regex(value, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));
        }
        catch (Exception error) when (error is NotSupportedException or ArgumentException)
        {
            try
            {
                return new Regex(value, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            }
            catch (ArgumentException)
            {
                return new Regex("(?!)", RegexOptions.CultureInvariant);
            }
        }
    });

    static string FormulaKeys(string varKeys)
    {
        var chars = varKeys.ToCharArray();
        for (int index = 0; index < chars.Length; index++)
        {
            if (chars[index] is >= '0' and <= '9') chars[index] = '#';
        }
        return new string(chars);
    }

    static string FormulaSlice(string varKeys, string keys)
    {
        int first = keys.IndexOf('#');
        if (first < 0 || first >= varKeys.Length) return "";
        int last = keys.LastIndexOf('#');
        int end = Math.Min(varKeys.Length - 1, last);
        return end < first ? "" : varKeys.Substring(first, end - first + 1);
    }

    static string WmiOf(string vin)
    {
        string code = vin.Length >= 3 ? vin[..3] : vin;
        if (code.Length >= 3 && code[2] == '9' && vin.Length >= 14) code += vin[11..14];
        return code;
    }

    static string DescriptorOf(string vin)
    {
        string padded = (vin.Trim() + new string('*', 17))[..17];
        string built = padded[..8] + "*" + padded[9..];
        int width = padded.Length >= 3 && padded[2] == '9' ? 14 : 11;
        return built[..width].ToUpperInvariant();
    }

    static ModelYear? ModelYearRaw(string vin, int? vehicleType, int? truckType, int limit)
    {
        if (vin.Length < 10) return null;
        char pos = vin[9];
        int? year = pos switch
        {
            >= 'A' and <= 'H' => 2010 + pos - 'A',
            >= 'J' and <= 'N' => 2010 + pos - 'A' - 1,
            'P' => 2023,
            >= 'R' and <= 'T' => 2010 + pos - 'A' - 3,
            >= 'V' and <= 'Y' => 2010 + pos - 'A' - 4,
            >= '1' and <= '9' => 2031 + pos - '1',
            _ => null,
        };
        if (year is not int value) return null;
        bool conclusive = false;
        bool car = IsCar(vehicleType, truckType);
        char pos7 = vin.Length >= 7 ? vin[6] : '\0';
        if (car && pos7 is >= '0' and <= '9')
        {
            value -= 30;
            conclusive = true;
        }
        if (car && char.IsLetter(pos7)) conclusive = true;
        if (value > limit)
        {
            value -= 30;
            conclusive = true;
        }
        return new ModelYear(value, conclusive);
    }

    static bool IsCar(int? vehicleType, int? truckType) =>
        vehicleType is 2 or 7 || (vehicleType == 3 && truckType == 1);

    static bool IsDigits(string? value) =>
        !string.IsNullOrEmpty(value) && value.All(ch => ch is >= '0' and <= '9');

    static string? Coalesce(SqliteDataReader reader, int updated, int created)
    {
        if (!reader.IsDBNull(updated)) return reader.GetString(updated);
        return reader.IsDBNull(created) ? null : reader.GetString(created);
    }

    static DateTime? ParseTimestamp(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateTime.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
            ? DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified)
            : null;
    }

    static Dictionary<int, ElementInfo> LoadElements(SqliteConnection connection)
    {
        var result = new Dictionary<int, ElementInfo>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, lookuptable, datatype FROM element";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result[reader.GetInt32(0)] = new ElementInfo
            {
                Name = reader.IsDBNull(1) ? "" : reader.GetString(1),
                Lookup = reader.IsDBNull(2) ? null : reader.GetString(2),
                DataType = reader.IsDBNull(3) ? null : reader.GetString(3),
            };
        }
        return result;
    }

    static Dictionary<string, Dictionary<string, string>> LoadLookups(SqliteConnection connection)
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT table_name, id, name FROM lookup";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            string table = reader.GetString(0);
            if (!result.TryGetValue(table, out Dictionary<string, string>? names))
                result[table] = names = new Dictionary<string, string>(StringComparer.Ordinal);
            names[reader.GetInt64(1).ToString(CultureInfo.InvariantCulture)] = reader.IsDBNull(2) ? "" : reader.GetString(2);
        }
        return result;
    }

    static List<Conversion> LoadConversions(SqliteConnection connection)
    {
        var result = new List<Conversion>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, fromelementid, toelementid, formula FROM conversion ORDER BY id";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Conversion(reader.GetInt64(0), reader.GetInt32(1), reader.GetInt32(2), reader.IsDBNull(3) ? "" : reader.GetString(3)));
        }
        return result;
    }

    sealed class Item
    {
        public int Element;
        public string? Attribute;
        public string? Value;
        public string Keys = "";
        public int Priority;
        public DateTime? Created;
        public long? Pattern;
        public long? Schema;
        public int Order;
    }

    sealed class ElementInfo
    {
        public string Name = "";
        public string? Lookup;
        public string? DataType;
    }

    readonly record struct Conversion(long Id, int FromElement, int ToElement, string Formula);
    readonly record struct WmiRow(long Id, int? VehicleType, int? TruckType, DateTime? Published);
    readonly record struct ModelYear(int Year, bool Conclusive);
}
