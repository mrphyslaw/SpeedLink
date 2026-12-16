using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SpeedLink.J2534;

public enum J2534AdapterKind { Tactrix, MongoosePlusIsoCan3, Installed }

public sealed record J2534Driver(string Name, string LibraryPath, J2534AdapterKind Kind = J2534AdapterKind.Tactrix)
{
    public bool Experimental => Kind == J2534AdapterKind.MongoosePlusIsoCan3;
    public string AdapterName => Name + (Experimental ? " (experimental)" : "");
    public override string ToString() => Name;
}

public enum PassThruRegistryView { Registry32, Registry64 }

/// <summary>One PassThruSupport.04.04 registry entry. Tests supply these instead of a device.</summary>
public sealed record PassThruRegistration(
    string KeyName,
    string? Name,
    string? Vendor,
    string? FunctionLibrary,
    bool Iso15765,
    PassThruRegistryView View);

public static class J2534Drivers
{
    public const string NoneInstalledMessage =
        "No J2534 PassThru devices are installed. Install the manufacturer's driver and refresh devices. The other adapters remain available.";

    /// <summary>
    /// Registered 04.04 PassThru interfaces a win-x86 process can load.
    /// Installed returns every interface. Openport and Mongoose-Plus ISO/CAN3 are classified inside that list. No arbitrary DLL browsing.
    /// </summary>
    public static IReadOnlyList<J2534Driver> Discover(J2534AdapterKind kind = J2534AdapterKind.Tactrix)
    {
        if (!OperatingSystem.IsWindows())
            return [];
        return DiscoverFrom(kind, ReadRegistrations([PassThruRegistryView.Registry32, PassThruRegistryView.Registry64]), ResolveForWinX86);
    }

    /// <summary>
    /// Chooses devices from registry entries. The resolver returns the vendor-registered library path when that DLL can be loaded, or null to skip the entry.
    /// The returned path is the registered path. Nothing is copied.
    /// </summary>
    public static IReadOnlyList<J2534Driver> DiscoverFrom(
        J2534AdapterKind kind,
        IEnumerable<PassThruRegistration> registrations,
        Func<PassThruRegistration, string?> resolveLoadableLibrary)
    {
        var result = new List<J2534Driver>();
        foreach (var entry in registrations)
        {
            string name = string.IsNullOrWhiteSpace(entry.Name) ? entry.KeyName : entry.Name.Trim();
            string vendor = entry.Vendor?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(name))
                continue;
            var classified = Classify(name, vendor, entry.Iso15765);
            if (kind != J2534AdapterKind.Installed && classified != kind)
                continue;
            string? path = resolveLoadableLibrary(entry);
            if (string.IsNullOrWhiteSpace(path) || result.Any(item => item.LibraryPath.Equals(path, StringComparison.OrdinalIgnoreCase)))
                continue;
            string display = classified == J2534AdapterKind.Installed ? DeviceLabel(name, vendor) : name;
            result.Add(new(display, path, classified));
        }
        return result;
    }

    public static bool AcceptsRegistration(J2534AdapterKind kind, string name, string vendor, bool iso15765)
    {
        if (kind == J2534AdapterKind.Installed)
            return !string.IsNullOrWhiteSpace(name);
        if (kind == J2534AdapterKind.Tactrix)
            return name.Contains("Openport", StringComparison.OrdinalIgnoreCase) || vendor.Contains("Tactrix", StringComparison.OrdinalIgnoreCase);
        if (kind != J2534AdapterKind.MongoosePlusIsoCan3 || !iso15765)
            return false;
        string normalized = string.Concat(name.Replace("+", "Plus", StringComparison.Ordinal).Where(char.IsLetterOrDigit)).ToUpperInvariant();
        return normalized.Contains("MONGOOSEPLUS", StringComparison.Ordinal) &&
            (normalized.Contains("ISOCAN3", StringComparison.Ordinal) || normalized.Contains("ISO3", StringComparison.Ordinal));
    }

    private static J2534AdapterKind Classify(string name, string vendor, bool iso15765)
    {
        if (AcceptsRegistration(J2534AdapterKind.Tactrix, name, vendor, iso15765))
            return J2534AdapterKind.Tactrix;
        if (AcceptsRegistration(J2534AdapterKind.MongoosePlusIsoCan3, name, vendor, iso15765))
            return J2534AdapterKind.MongoosePlusIsoCan3;
        return J2534AdapterKind.Installed;
    }

    /// <summary>Library path an x86 process would load for this registration, or null when the DLL is missing or not 32-bit.</summary>
    public static string? ResolveForWinX86(PassThruRegistration registration)
    {
        if (!TryCandidateLibraryPath(registration.FunctionLibrary, registration.View, out string path))
            return null;
        // A 64-bit registry entry under System32 is the native 64-bit file. win-x86 cannot load it,
        // and a 32-bit process would be redirected to a different directory if it used that path.
        if (registration.View == PassThruRegistryView.Registry64 && IsUnderSystemDirectory(path))
            return null;
        return File.Exists(path) && IsWinX86Library(path) ? path : null;
    }

    /// <summary>Registered path, with the 32-bit System32 location when a 64-bit process is inspecting the 32-bit view.</summary>
    public static string CandidateLibraryPath(string registeredPath, PassThruRegistryView view)
    {
        if (!TryCandidateLibraryPath(registeredPath, view, out string path))
            throw new ArgumentException("The registered library path is not usable.", nameof(registeredPath));
        return path;
    }

    private static bool TryCandidateLibraryPath(string? registeredPath, PassThruRegistryView view, out string path)
    {
        path = "";
        if (string.IsNullOrWhiteSpace(registeredPath))
            return false;
        try
        {
            path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(registeredPath.Trim()));
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return false;
        }
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System) + Path.DirectorySeparatorChar;
        if (view == PassThruRegistryView.Registry32 && Environment.Is64BitProcess && path.StartsWith(system, StringComparison.OrdinalIgnoreCase))
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), path[system.Length..]);
        return true;
    }

    [SupportedOSPlatform("windows")]
    private static List<PassThruRegistration> ReadRegistrations(IEnumerable<PassThruRegistryView> views)
    {
        var found = new List<PassThruRegistration>();
        foreach (var view in views)
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, ToRegistryView(view));
            using var support = machine.OpenSubKey(@"SOFTWARE\PassThruSupport.04.04");
            if (support is null)
                continue;
            foreach (var keyName in support.GetSubKeyNames())
            {
                using var key = support.OpenSubKey(keyName);
                if (key is null)
                    continue;
                found.Add(new(
                    keyName,
                    key.GetValue("Name") as string,
                    key.GetValue("Vendor") as string,
                    key.GetValue("FunctionLibrary") as string,
                    key.GetValue("ISO15765") is int capability && capability > 0,
                    view));
            }
        }
        return found;
    }

    [SupportedOSPlatform("windows")]
    private static RegistryView ToRegistryView(PassThruRegistryView view) =>
        view == PassThruRegistryView.Registry32 ? RegistryView.Registry32 : RegistryView.Registry64;

    private static string DeviceLabel(string name, string vendor) =>
        string.IsNullOrWhiteSpace(vendor) || name.Contains(vendor, StringComparison.OrdinalIgnoreCase) ? name : $"{name} · {vendor}";

    private static bool IsUnderSystemDirectory(string path)
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System) + Path.DirectorySeparatorChar;
        return path.StartsWith(system, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWinX86Library(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 0x40 || reader.ReadUInt16() != 0x5A4D)
                return false;
            stream.Position = 0x3C;
            int pe = reader.ReadInt32();
            if (pe < 0 || pe > stream.Length - 6)
                return false;
            stream.Position = pe;
            return reader.ReadUInt32() == 0x00004550 && reader.ReadUInt16() == 0x014C;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or EndOfStreamException or ArgumentException)
        {
            return false;
        }
    }
}
