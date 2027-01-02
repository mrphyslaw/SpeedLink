using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using SpeedLink.Core;
using Microsoft.Data.Sqlite;

namespace SpeedLink.VpicBuild;

public sealed record VpicRelease(string FileName, string DownloadUrl, string ReleaseDate);

public sealed record VpicBuildResult(string SqlitePath, string GzipPath, long SqliteBytes, long GzipBytes, string ReleaseDate, int PatternRows);

/// <summary>
/// Builds the decode-complete NHTSA vPIC SQLite subset from the plain PostgreSQL dump.
/// WMIYearValidChars and tables the decoder does not query are omitted. Pattern rows needed for
/// make, model, year, and engine are kept. The catalog is a United States government work.
/// </summary>
public static class VpicDatabaseBuilder
{
    public const string Product = "NHTSA vPICList_lite";
    public const string Credit = "United States government work. National Highway Traffic Safety Administration Product Information Catalog and Vehicle Listing. https://vpic.nhtsa.dot.gov/";
    const string DownloadsPage = "https://vpic.nhtsa.dot.gov/downloads/";
    const int Revision = 1;
    static readonly HashSet<int> ExcludedPatternElements = [26, 27, 29, 39];
    static readonly Regex ReleaseLink = new(
        "href=[\"'](?<url>/downloads/(?<file>vPICList_lite_(?<stamp>\\d{4}_\\d{2})\\.plain\\.zip))[\"']",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex UpdatedOn = new(
        @"updated on (?<month>\d{1,2})/(?<day>\d{1,2})/(?<year>\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static VpicRelease ParseDownloadsPage(string html)
    {
        Match best = ReleaseLink.Matches(html).Cast<Match>()
            .OrderByDescending(match => match.Groups["stamp"].Value, StringComparer.Ordinal)
            .FirstOrDefault() ?? throw new InvalidDataException("The NHTSA downloads page did not list a vPICList_lite plain database.");
        int windowStart = best.Index;
        string window = html.Substring(windowStart, Math.Min(1500, html.Length - windowStart));
        Match date = UpdatedOn.Match(window);
        string release = date.Success
            ? $"{date.Groups["year"].Value}-{int.Parse(date.Groups["month"].Value, CultureInfo.InvariantCulture):00}-{int.Parse(date.Groups["day"].Value, CultureInfo.InvariantCulture):00}"
            : throw new InvalidDataException("The NHTSA downloads page did not include an updated-on date for the plain database.");
        return new VpicRelease(best.Groups["file"].Value, "https://vpic.nhtsa.dot.gov" + best.Groups["url"].Value, release);
    }

    public static async Task<VpicBuildResult> DownloadAndBuildAsync(string cacheDirectory, string gzipPath, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(cacheDirectory);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SpeedLink", "0.8"));
        string html = await http.GetStringAsync(DownloadsPage, cancellation);
        VpicRelease release = ParseDownloadsPage(html);
        string zipPath = Path.Combine(cacheDirectory, release.FileName);
        if (!File.Exists(zipPath))
        {
            Console.WriteLine("Downloading " + release.DownloadUrl);
            string partial = zipPath + ".partial";
            using var response = await http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellation);
            response.EnsureSuccessStatusCode();
            await using (var network = await response.Content.ReadAsStreamAsync(cancellation))
            await using (var file = File.Create(partial))
                await network.CopyToAsync(file, cancellation);
            File.Move(partial, zipPath, overwrite: true);
        }
        string sqlPath = Path.Combine(cacheDirectory, "vPICList_lite_" + StampOf(release.FileName) + ".sql");
        if (!File.Exists(sqlPath))
        {
            using var archive = ZipFile.OpenRead(zipPath);
            ZipArchiveEntry entry = archive.Entries.FirstOrDefault(item => item.Name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("The vPIC download did not contain a SQL file.");
            Console.WriteLine("Extracting " + entry.Name);
            entry.ExtractToFile(sqlPath, overwrite: true);
        }
        return BuildFromSql(sqlPath, Path.Combine(cacheDirectory, "vpic.sqlite"), gzipPath, release.ReleaseDate);
    }

    public static VpicBuildResult BuildFromSql(string sqlPath, string sqlitePath, string gzipPath, string releaseDate)
    {
        VinCatalog.EnsureNative();
        if (!File.Exists(sqlPath)) throw new FileNotFoundException("vPIC SQL dump was not found.", sqlPath);
        Directory.CreateDirectory(Path.GetDirectoryName(sqlitePath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(gzipPath))!);
        string stamp = Stamp(sqlPath, releaseDate);
        string stampPath = sqlitePath + ".stamp";
        if (File.Exists(stampPath) && File.Exists(sqlitePath) && File.Exists(gzipPath) && File.ReadAllText(stampPath) == stamp)
            return Describe(sqlitePath, gzipPath, releaseDate);

        TryDelete(sqlitePath);
        TryDelete(gzipPath);
        TryDelete(stampPath);
        TryDelete(sqlitePath + "-wal");
        TryDelete(sqlitePath + "-shm");
        var started = DateTime.UtcNow;
        Console.WriteLine("Pass 1: elements and vehicle-spec patterns");
        var elements = new Dictionary<int, ElementRow>();
        var specRows = new List<SpecRow>(250_000);
        Scan(sqlPath, ["element", "vehiclespecpattern"], (name, map, fields) =>
        {
            if (name == "element")
            {
                int id = Int(Field(fields, map, "id"));
                elements[id] = new ElementRow(
                    id,
                    Field(fields, map, "name"),
                    Field(fields, map, "lookuptable"),
                    Field(fields, map, "datatype"),
                    Field(fields, map, "decode"),
                    Field(fields, map, "isprivate"),
                    Field(fields, map, "groupname"));
            }
            else
            {
                specRows.Add(new SpecRow(
                    Long(Field(fields, map, "id")),
                    Long(Field(fields, map, "vspecschemapatternid")),
                    Field(fields, map, "iskey") == "t",
                    Int(Field(fields, map, "elementid")),
                    Field(fields, map, "attributeid"),
                    Field(fields, map, "createdon"),
                    Field(fields, map, "updatedon")));
            }
        });

        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ElementRow row in elements.Values)
        {
            if (row.Name is not null) names.TryAdd(row.Name, row.Id);
        }
        var engineIds = new HashSet<int>(elements.Values.Where(row => (row.Group ?? "").StartsWith("Engine", StringComparison.Ordinal)).Select(row => row.Id));
        if (names.TryGetValue("Model", out int modelId)) engineIds.Add(modelId);
        if (names.TryGetValue("Drive Type", out int driveId)) engineIds.Add(driveId);
        var producers = new HashSet<long>();
        foreach (SpecRow row in specRows)
        {
            if (!row.Key && engineIds.Contains(row.Element)) producers.Add(row.SchemaPattern);
        }
        var keyIds = new HashSet<int>();
        foreach (SpecRow row in specRows)
        {
            if (row.Key && producers.Contains(row.SchemaPattern)) keyIds.Add(row.Element);
        }
        var keep = new HashSet<int>(engineIds);
        keep.UnionWith(keyIds);
        var lookupTables = new HashSet<string>(StringComparer.Ordinal);
        foreach (int id in keep)
        {
            string? table = elements[id].Lookup;
            if (!string.IsNullOrEmpty(table) && table is not ("Make" or "Model")) lookupTables.Add(table.ToLowerInvariant());
        }
        Console.WriteLine($"Keep {keep.Count} elements, {producers.Count} vehicle-spec producers");

        try
        {
            using (var connection = new SqliteConnection(ConnectionString(sqlitePath)))
            {
            connection.Open();
            Execute(connection, "PRAGMA journal_mode=OFF");
            Execute(connection, "PRAGMA synchronous=OFF");
            Execute(connection, "PRAGMA temp_store=MEMORY");
            Execute(connection, "PRAGMA cache_size=-131072");
            Execute(connection, "PRAGMA locking_mode=EXCLUSIVE");
            foreach (string statement in Schema)
                Execute(connection, statement);
            using var transaction = connection.BeginTransaction();
            using (var source = Insert(connection, transaction, "INSERT INTO source(product, release, credit) VALUES (?, ?, ?)", 3))
                source.Add(Product, releaseDate, Credit);
            using (var element = Insert(connection, transaction, "INSERT INTO element(id, name, lookuptable, datatype, decode, isprivate, groupname) VALUES (?, ?, ?, ?, ?, ?, ?)", 7))
            {
                foreach (ElementRow row in elements.Values)
                    element.Add(row.Id, row.Name, row.Lookup, row.DataType, row.Decode, Flag(row.IsPrivate), row.Group);
            }
            int specCount = 0;
            using (var spec = Insert(connection, transaction, "INSERT INTO vehiclespecpattern(id, vspecschemapatternid, iskey, elementid, attributeid, createdon, updatedon) VALUES (?, ?, ?, ?, ?, ?, ?)", 7))
            {
                foreach (SpecRow row in specRows)
                {
                    if (!producers.Contains(row.SchemaPattern)) continue;
                    if (!row.Key && !engineIds.Contains(row.Element)) continue;
                    spec.Add(row.Id, row.SchemaPattern, row.Key ? 1 : 0, row.Element, row.Attribute, row.Created, row.Updated);
                    specCount++;
                }
            }
            Console.WriteLine($"Kept vehicle spec rows {specCount}");

            var wanted = new HashSet<string>(StringComparer.Ordinal)
            {
                "pattern", "make", "model", "make_model", "wmi", "wmi_make", "wmi_vinschema", "vinschema",
                "enginemodel", "enginemodelpattern", "conversion", "defaultvalue", "vinexception", "vindescriptor",
                "vehiclespecschema", "vspecschemapattern", "vehiclespecschema_model", "vehiclespecschema_year",
            };
            wanted.UnionWith(lookupTables);
            int patterns = 0;
            using var pattern = Insert(connection, transaction, "INSERT INTO pattern(id, vinschemaid, keys, elementid, attributeid, createdon, updatedon) VALUES (?, ?, ?, ?, ?, ?, ?)", 7);
            using var make = Insert(connection, transaction, "INSERT INTO make(id, name) VALUES (?, ?)", 2);
            using var model = Insert(connection, transaction, "INSERT INTO model(id, name) VALUES (?, ?)", 2);
            using var engineModel = Insert(connection, transaction, "INSERT INTO enginemodel(id, name) VALUES (?, ?)", 2);
            using var makeModel = Insert(connection, transaction, "INSERT INTO make_model(id, makeid, modelid) VALUES (?, ?, ?)", 3);
            using var wmiMake = Insert(connection, transaction, "INSERT INTO wmi_make(wmiid, makeid) VALUES (?, ?)", 2);
            using var wmi = Insert(connection, transaction, "INSERT INTO wmi(id, wmi, vehicletypeid, trucktypeid, publicavailabilitydate, createdon, updatedon) VALUES (?, ?, ?, ?, ?, ?, ?)", 7);
            using var wmiSchema = Insert(connection, transaction, "INSERT INTO wmi_vinschema(id, wmiid, vinschemaid, yearfrom, yearto) VALUES (?, ?, ?, ?, ?)", 5);
            using var schema = Insert(connection, transaction, "INSERT INTO vinschema(id, tobeqced) VALUES (?, ?)", 2);
            using var enginePattern = Insert(connection, transaction, "INSERT INTO enginemodelpattern(id, enginemodelid, elementid, attributeid, createdon, updatedon) VALUES (?, ?, ?, ?, ?, ?)", 6);
            using var conversion = Insert(connection, transaction, "INSERT INTO conversion(id, fromelementid, toelementid, formula) VALUES (?, ?, ?, ?)", 4);
            using var defaults = Insert(connection, transaction, "INSERT INTO defaultvalue(id, elementid, vehicletypeid, defaultvalue, createdon, updatedon) VALUES (?, ?, ?, ?, ?, ?)", 6);
            using var exception = Insert(connection, transaction, "INSERT INTO vinexception(id, vin, checkdigit) VALUES (?, ?, ?)", 3);
            using var descriptor = Insert(connection, transaction, "INSERT INTO vindescriptor(id, descriptor, modelyear) VALUES (?, ?, ?)", 3);
            using var specSchema = Insert(connection, transaction, "INSERT INTO vehiclespecschema(id, makeid, vehicletypeid, tobeqced) VALUES (?, ?, ?, ?)", 4);
            using var specPattern = Insert(connection, transaction, "INSERT INTO vspecschemapattern(id, schemaid) VALUES (?, ?)", 2);
            using var specModel = Insert(connection, transaction, "INSERT INTO vehiclespecschema_model(id, vehiclespecschemaid, modelid) VALUES (?, ?, ?)", 3);
            using var specYear = Insert(connection, transaction, "INSERT INTO vehiclespecschema_year(id, vehiclespecschemaid, year) VALUES (?, ?, ?)", 3);
            using var lookup = Insert(connection, transaction, "INSERT OR IGNORE INTO lookup(table_name, id, name) VALUES (?, ?, ?)", 3);
            Console.WriteLine("Pass 2: import");
            Scan(sqlPath, wanted, (name, map, fields) =>
            {
                if (name == "pattern")
                {
                    int elementId = Int(Field(fields, map, "elementid"));
                    if (!keep.Contains(elementId) || ExcludedPatternElements.Contains(elementId)) return;
                    ElementRow info = elements[elementId];
                    if (string.IsNullOrEmpty(info.Decode) || info.IsPrivate == "t") return;
                    pattern.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "vinschemaid")), Field(fields, map, "keys"), elementId, Field(fields, map, "attributeid"), Field(fields, map, "createdon"), Field(fields, map, "updatedon"));
                    patterns++;
                    if (patterns % 100_000 == 0) Console.WriteLine($"  patterns {patterns}");
                }
                else if (name is "make" or "model" or "enginemodel")
                {
                    Inserter target = name == "make" ? make : name == "model" ? model : engineModel;
                    target.Add(Long(Field(fields, map, "id")), Field(fields, map, "name"));
                }
                else if (name == "make_model")
                    makeModel.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "makeid")), Long(Field(fields, map, "modelid")));
                else if (name == "wmi_make")
                    wmiMake.Add(Long(Field(fields, map, "wmiid")), Long(Field(fields, map, "makeid")));
                else if (name == "wmi")
                    wmi.Add(Long(Field(fields, map, "id")), Field(fields, map, "wmi"), DbInt(Field(fields, map, "vehicletypeid")), DbInt(Field(fields, map, "trucktypeid")), Field(fields, map, "publicavailabilitydate"), Field(fields, map, "createdon"), Field(fields, map, "updatedon"));
                else if (name == "wmi_vinschema")
                    wmiSchema.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "wmiid")), Long(Field(fields, map, "vinschemaid")), Int(Field(fields, map, "yearfrom")), DbInt(Field(fields, map, "yearto")));
                else if (name == "vinschema")
                    schema.Add(Long(Field(fields, map, "id")), Flag(Field(fields, map, "tobeqced")));
                else if (name == "enginemodelpattern")
                {
                    int elementId = Int(Field(fields, map, "elementid"));
                    if (!keep.Contains(elementId)) return;
                    enginePattern.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "enginemodelid")), elementId, Field(fields, map, "attributeid"), Field(fields, map, "createdon"), Field(fields, map, "updatedon"));
                }
                else if (name == "conversion")
                    conversion.Add(Long(Field(fields, map, "id")), Int(Field(fields, map, "fromelementid")), Int(Field(fields, map, "toelementid")), Field(fields, map, "formula"));
                else if (name == "defaultvalue")
                {
                    int elementId = Int(Field(fields, map, "elementid"));
                    if (!keep.Contains(elementId)) return;
                    defaults.Add(Long(Field(fields, map, "id")), elementId, DbInt(Field(fields, map, "vehicletypeid")), Field(fields, map, "defaultvalue"), Field(fields, map, "createdon"), Field(fields, map, "updatedon"));
                }
                else if (name == "vinexception")
                    exception.Add(Long(Field(fields, map, "id")), Field(fields, map, "vin"), Flag(Field(fields, map, "checkdigit")));
                else if (name == "vindescriptor")
                    descriptor.Add(Long(Field(fields, map, "id")), Field(fields, map, "descriptor"), Int(Field(fields, map, "modelyear")));
                else if (name == "vehiclespecschema")
                    specSchema.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "makeid")), DbInt(Field(fields, map, "vehicletypeid")), Flag(Field(fields, map, "tobeqced")));
                else if (name == "vspecschemapattern")
                    specPattern.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "schemaid")));
                else if (name == "vehiclespecschema_model")
                    specModel.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "vehiclespecschemaid")), Long(Field(fields, map, "modelid")));
                else if (name == "vehiclespecschema_year")
                    specYear.Add(Long(Field(fields, map, "id")), Long(Field(fields, map, "vehiclespecschemaid")), Int(Field(fields, map, "year")));
                else if (lookupTables.Contains(name) && map.ContainsKey("id") && map.ContainsKey("name"))
                    lookup.Add(name, Long(Field(fields, map, "id")), Field(fields, map, "name"));
            });
            transaction.Commit();
            Console.WriteLine($"Pattern rows {patterns}");
            foreach (string index in Indexes) Execute(connection, index);
            }
            SqliteConnection.ClearAllPools();
            using (var vacuum = new SqliteConnection(ConnectionString(sqlitePath)))
            {
                vacuum.Open();
                Execute(vacuum, "VACUUM");
            }
            if (File.Exists(sqlitePath + "-wal"))
                throw new InvalidDataException("SQLite left a WAL file, so the catalog would be incomplete.");
            WriteGzip(sqlitePath, gzipPath);
            File.WriteAllText(stampPath, stamp);
            var result = Describe(sqlitePath, gzipPath, releaseDate);
            Console.WriteLine($"sqlite {result.SqliteBytes} bytes, gzip {result.GzipBytes} bytes, {(DateTime.UtcNow - started).TotalSeconds:0}s");
            return result;
        }
        catch
        {
            TryDelete(sqlitePath);
            TryDelete(gzipPath);
            TryDelete(stampPath);
            TryDelete(sqlitePath + "-wal");
            TryDelete(sqlitePath + "-shm");
            throw;
        }
    }

    static VpicBuildResult Describe(string sqlitePath, string gzipPath, string releaseDate)
    {
        VinCatalog.EnsureNative();
        SqliteConnection.ClearAllPools();
        using var connection = new SqliteConnection(ConnectionString(sqlitePath, readOnly: true));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM pattern";
        int patterns = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        return new VpicBuildResult(sqlitePath, gzipPath, new FileInfo(sqlitePath).Length, new FileInfo(gzipPath).Length, releaseDate, patterns);
    }

    static void WriteGzip(string sqlitePath, string gzipPath)
    {
        string partial = gzipPath + ".partial";
        using (var input = File.OpenRead(sqlitePath))
        using (var output = File.Create(partial))
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize))
            input.CopyTo(gzip);
        File.Move(partial, gzipPath, overwrite: true);
    }

    static string Stamp(string sqlPath, string releaseDate)
    {
        var info = new FileInfo(sqlPath);
        return $"{Revision}\n{releaseDate}\n{info.Length}\n{info.LastWriteTimeUtc.Ticks}";
    }

    static string StampOf(string fileName)
    {
        Match match = Regex.Match(fileName, @"vPICList_lite_(\d{4}_\d{2})", RegexOptions.CultureInvariant);
        return match.Success ? match.Groups[1].Value : throw new InvalidDataException("Unexpected vPIC file name " + fileName);
    }

    static void Scan(string path, IEnumerable<string> tables, Action<string, Dictionary<string, int>, string?[]> onRow)
    {
        var wanted = tables as HashSet<string> ?? new HashSet<string>(tables, StringComparer.Ordinal);
        using var reader = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 20);
        string? current = null;
        Dictionary<string, int>? columns = null;
        while (reader.ReadLine() is string line)
        {
            if (current is null)
            {
                if (!line.StartsWith("COPY vpic.", StringComparison.Ordinal)) continue;
                int space = line.IndexOf(' ', 10);
                if (space < 0) continue;
                string name = line[10..space];
                if (!wanted.Contains(name))
                {
                    while (reader.ReadLine() is string skip && skip != "\\.") { }
                    continue;
                }
                int open = line.IndexOf('(');
                int close = line.IndexOf(')');
                columns = Map(line[(open + 1)..close].Split(", "));
                current = name;
                continue;
            }
            if (line == "\\.")
            {
                current = null;
                columns = null;
                continue;
            }
            onRow(current, columns!, Split(line));
        }
    }

    static Dictionary<string, int> Map(string[] columns)
    {
        var map = new Dictionary<string, int>(columns.Length, StringComparer.Ordinal);
        for (int index = 0; index < columns.Length; index++) map[columns[index]] = index;
        return map;
    }

    static string?[] Split(string line)
    {
        string[] parts = line.Split('\t');
        var fields = new string?[parts.Length];
        for (int index = 0; index < parts.Length; index++) fields[index] = Unescape(parts[index]);
        return fields;
    }

    static string? Unescape(string field)
    {
        if (field == "\\N") return null;
        if (!field.Contains('\\', StringComparison.Ordinal)) return field;
        return field.Replace("\\n", "\n", StringComparison.Ordinal)
            .Replace("\\t", "\t", StringComparison.Ordinal)
            .Replace("\\r", "\r", StringComparison.Ordinal)
            .Replace("\\\\", "\\", StringComparison.Ordinal);
    }

    static string? Field(string?[] fields, Dictionary<string, int> map, string name) =>
        map.TryGetValue(name, out int index) && index < fields.Length ? fields[index] : throw new InvalidDataException("Missing column " + name);

    static int Int(string? value) => int.Parse(value ?? throw new InvalidDataException("Missing integer."), CultureInfo.InvariantCulture);
    static long Long(string? value) => long.Parse(value ?? throw new InvalidDataException("Missing integer."), CultureInfo.InvariantCulture);
    static object DbInt(string? value) => string.IsNullOrEmpty(value) ? DBNull.Value : int.Parse(value, CultureInfo.InvariantCulture);
    static int Flag(string? value) => value == "t" ? 1 : 0;

    static string ConnectionString(string path, bool readOnly = false) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
        Pooling = false,
    }.ToString();

    static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    static Inserter Insert(SqliteConnection connection, SqliteTransaction transaction, string sql, int count) => new(connection, transaction, sql, count);

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static readonly string[] Schema =
    [
        "CREATE TABLE source(product TEXT, release TEXT, credit TEXT)",
        "CREATE TABLE element(id INTEGER PRIMARY KEY, name TEXT, lookuptable TEXT, datatype TEXT, decode TEXT, isprivate INTEGER, groupname TEXT)",
        "CREATE TABLE pattern(id INTEGER PRIMARY KEY, vinschemaid INTEGER, keys TEXT, elementid INTEGER, attributeid TEXT, createdon TEXT, updatedon TEXT)",
        "CREATE TABLE wmi(id INTEGER PRIMARY KEY, wmi TEXT, vehicletypeid INTEGER, trucktypeid INTEGER, publicavailabilitydate TEXT, createdon TEXT, updatedon TEXT)",
        "CREATE TABLE wmi_vinschema(id INTEGER PRIMARY KEY, wmiid INTEGER, vinschemaid INTEGER, yearfrom INTEGER, yearto INTEGER)",
        "CREATE TABLE vinschema(id INTEGER PRIMARY KEY, tobeqced INTEGER)",
        "CREATE TABLE make(id INTEGER PRIMARY KEY, name TEXT)",
        "CREATE TABLE model(id INTEGER PRIMARY KEY, name TEXT)",
        "CREATE TABLE make_model(id INTEGER PRIMARY KEY, makeid INTEGER, modelid INTEGER)",
        "CREATE TABLE wmi_make(wmiid INTEGER, makeid INTEGER)",
        "CREATE TABLE enginemodel(id INTEGER PRIMARY KEY, name TEXT)",
        "CREATE TABLE enginemodelpattern(id INTEGER PRIMARY KEY, enginemodelid INTEGER, elementid INTEGER, attributeid TEXT, createdon TEXT, updatedon TEXT)",
        "CREATE TABLE conversion(id INTEGER PRIMARY KEY, fromelementid INTEGER, toelementid INTEGER, formula TEXT)",
        "CREATE TABLE lookup(table_name TEXT, id INTEGER, name TEXT, PRIMARY KEY(table_name, id))",
        "CREATE TABLE defaultvalue(id INTEGER PRIMARY KEY, elementid INTEGER, vehicletypeid INTEGER, defaultvalue TEXT, createdon TEXT, updatedon TEXT)",
        "CREATE TABLE vinexception(id INTEGER PRIMARY KEY, vin TEXT, checkdigit INTEGER)",
        "CREATE TABLE vindescriptor(id INTEGER PRIMARY KEY, descriptor TEXT, modelyear INTEGER)",
        "CREATE TABLE vehiclespecschema(id INTEGER PRIMARY KEY, makeid INTEGER, vehicletypeid INTEGER, tobeqced INTEGER)",
        "CREATE TABLE vspecschemapattern(id INTEGER PRIMARY KEY, schemaid INTEGER)",
        "CREATE TABLE vehiclespecschema_model(id INTEGER PRIMARY KEY, vehiclespecschemaid INTEGER, modelid INTEGER)",
        "CREATE TABLE vehiclespecschema_year(id INTEGER PRIMARY KEY, vehiclespecschemaid INTEGER, year INTEGER)",
        "CREATE TABLE vehiclespecpattern(id INTEGER PRIMARY KEY, vspecschemapatternid INTEGER, iskey INTEGER, elementid INTEGER, attributeid TEXT, createdon TEXT, updatedon TEXT)",
    ];

    static readonly string[] Indexes =
    [
        "CREATE INDEX ix_pattern_schema ON pattern(vinschemaid, elementid)",
        "CREATE INDEX ix_wmi ON wmi(wmi)",
        "CREATE INDEX ix_wvs ON wmi_vinschema(wmiid)",
        "CREATE INDEX ix_mm ON make_model(modelid)",
        "CREATE INDEX ix_emp ON enginemodelpattern(enginemodelid)",
        "CREATE INDEX ix_vd ON vindescriptor(descriptor)",
        "CREATE INDEX ix_vsp ON vehiclespecpattern(vspecschemapatternid)",
        "CREATE INDEX ix_vx ON vinexception(vin)",
    ];

    sealed class Inserter : IDisposable
    {
        readonly SqliteCommand command;
        readonly SqliteParameter[] parameters;

        public Inserter(SqliteConnection connection, SqliteTransaction transaction, string sql, int count)
        {
            command = connection.CreateCommand();
            command.Transaction = transaction;
            parameters = new SqliteParameter[count];
            var text = new StringBuilder(sql.Length + count * 3);
            int seen = 0;
            foreach (char ch in sql)
            {
                if (ch != '?')
                {
                    text.Append(ch);
                    continue;
                }
                string name = "$p" + seen.ToString(CultureInfo.InvariantCulture);
                text.Append(name);
                parameters[seen] = command.CreateParameter();
                parameters[seen].ParameterName = name;
                command.Parameters.Add(parameters[seen]);
                seen++;
            }
            if (seen != count) throw new InvalidOperationException("Placeholder count does not match " + count + ".");
            command.CommandText = text.ToString();
            command.Prepare();
        }

        public void Add(params object?[] values)
        {
            for (int index = 0; index < values.Length; index++)
                parameters[index].Value = values[index] ?? DBNull.Value;
            command.ExecuteNonQuery();
        }

        public void Dispose() => command.Dispose();
    }

    sealed record ElementRow(int Id, string? Name, string? Lookup, string? DataType, string? Decode, string? IsPrivate, string? Group);
    readonly record struct SpecRow(long Id, long SchemaPattern, bool Key, int Element, string? Attribute, string? Created, string? Updated);
}
