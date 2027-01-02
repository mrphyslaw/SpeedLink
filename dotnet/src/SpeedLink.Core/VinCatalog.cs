using System.Security.Cryptography;

namespace SpeedLink.Core;

/// <summary>Extracts the embedded NHTSA vPIC catalog once and reopens that file.</summary>
public static class VinCatalog
{
    public const string ResourceName = "SpeedLink.Vpic.sqlite.gz";

    public static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpeedLink");

    public static string DefaultPath() => Path.Combine(DefaultDirectory(), "vpic.sqlite");

    public static void EnsureNative()
    {
        if (Interlocked.Exchange(ref nativeReady, 1) == 1) return;
        SQLitePCL.Batteries_V2.Init();
    }

    /// <summary>
    /// Writes <paramref name="destination"/> from a gzip stream when the saved gzip hash differs.
    /// A later launch with the same hash opens the file and does not use the network.
    /// </summary>
    public static string EnsureExtracted(Stream gzip, string destination)
    {
        using var buffer = new MemoryStream();
        gzip.CopyTo(buffer);
        byte[] payload = buffer.ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        string? directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string stampPath = destination + ".sha256";
        if (File.Exists(destination) && File.Exists(stampPath) &&
            string.Equals(File.ReadAllText(stampPath).Trim(), hash, StringComparison.OrdinalIgnoreCase))
            return destination;

        string partial = destination + ".partial";
        using (var input = new MemoryStream(payload, writable: false))
        using (var decompressed = new System.IO.Compression.GZipStream(input, System.IO.Compression.CompressionMode.Decompress))
        using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
            decompressed.CopyTo(output);
        try
        {
            File.Move(partial, destination, overwrite: true);
        }
        catch (IOException) when (File.Exists(destination))
        {
            TryDelete(partial);
            return destination;
        }
        File.WriteAllText(stampPath, hash);
        return destination;
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static int nativeReady;
}
