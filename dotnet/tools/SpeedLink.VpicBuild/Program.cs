using SpeedLink.VpicBuild;

string? gzip = null;
string? sql = null;
string? cache = null;
string? release = null;
for (int index = 0; index < args.Length; index++)
{
    string Next() => index + 1 < args.Length ? args[++index] : throw new ArgumentException("Missing value after " + args[index]);
    switch (args[index])
    {
        case "--gzip": gzip = Next(); break;
        case "--sql": sql = Next(); break;
        case "--cache": cache = Next(); break;
        case "--release": release = Next(); break;
        default: throw new ArgumentException("Unknown argument " + args[index]);
    }
}
if (string.IsNullOrWhiteSpace(gzip))
{
    Console.Error.WriteLine("Usage: SpeedLink.VpicBuild --gzip <path> [--sql <dump> --release <yyyy-MM-dd>] [--cache <dir>]");
    return 2;
}
string cacheDirectory = cache ?? Path.Combine(Path.GetTempPath(), "SpeedLink-vpic");
VpicBuildResult result = sql is null
    ? await VpicDatabaseBuilder.DownloadAndBuildAsync(cacheDirectory, gzip)
    : VpicDatabaseBuilder.BuildFromSql(sql, Path.Combine(cacheDirectory, "vpic.sqlite"), gzip, release ?? throw new ArgumentException("--sql requires --release yyyy-MM-dd."));
Console.WriteLine($"release {result.ReleaseDate}");
Console.WriteLine($"patterns {result.PatternRows}");
Console.WriteLine($"sqlite {result.SqliteBytes} bytes");
Console.WriteLine($"gzip {result.GzipBytes} bytes");
return 0;
