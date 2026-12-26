using SpeedLink.Core;
using SpeedLink.J2534;

namespace SpeedLink.Tests;

public class J2534DriverTests
{
    [Theory]
    [InlineData("Mongoose-Plus ISO/CAN3", true, true)]
    [InlineData("MongoosePlus ISO3", true, true)]
    [InlineData("Mongoose+ ISO/CAN 3", true, true)]
    [InlineData("Drew Technologies Mongoose-Plus ISO/CAN3", true, true)]
    [InlineData("mongoose-plus iso/can3", true, true)]
    [InlineData("Mongoose-Plus ISO/CAN3", false, false)]
    [InlineData("MongoosePro ISO/CAN", true, false)]
    [InlineData("Mongoose-Plus ISO/CAN2", true, false)]
    [InlineData("Mongoose-Plus Ford3", true, false)]
    [InlineData("Mongoose-Plus GM3", true, false)]
    [InlineData("Openport 2.0", true, false)]
    public void experimental_discovery_requires_the_candidate_model_and_iso15765(string name, bool iso15765, bool expected)
        => Assert.Equal(expected, J2534Drivers.AcceptsRegistration(J2534AdapterKind.MongoosePlusIsoCan3, name, "Drew Technologies", iso15765));

    [Fact]
    public void candidate_selection_preserves_existing_tactrix_discovery()
    {
        Assert.True(J2534Drivers.AcceptsRegistration(J2534AdapterKind.Tactrix, "Openport 2.0", "", false));
        Assert.True(J2534Drivers.AcceptsRegistration(J2534AdapterKind.Tactrix, "Other registered name", "Tactrix", false));
        Assert.False(J2534Drivers.AcceptsRegistration(J2534AdapterKind.Tactrix, "Mongoose-Plus ISO/CAN3", "Drew Technologies", true));
        Assert.False(J2534Drivers.AcceptsRegistration((J2534AdapterKind)99, "Mongoose-Plus ISO/CAN3", "Drew Technologies", true));
    }

    [Fact]
    public void registered_identity_keeps_candidate_status_separate_from_tactrix()
    {
        var candidate = new J2534Driver("Mongoose-Plus ISO/CAN3", "registered.dll", J2534AdapterKind.MongoosePlusIsoCan3);
        Assert.True(candidate.Experimental);
        Assert.Equal("Mongoose-Plus ISO/CAN3 (experimental)", candidate.AdapterName);
        Assert.False(new J2534Driver("Openport 2.0", "registered.dll").Experimental);
    }

    [Fact]
    public void installed_selection_lists_loadable_devices_from_both_registry_views()
    {
        var registrations = new[]
        {
            new PassThruRegistration("op", "Openport 2.0", "Tactrix", @"C:\Vendor\op20pt32.dll", false, PassThruRegistryView.Registry32),
            new PassThruRegistration("cardaq", "CarDAQ-Plus", "Drew Technologies", @"C:\Vendor\cardaq32.dll", true, PassThruRegistryView.Registry64),
            new PassThruRegistration("wide", "64-bit only", "Vendor", @"C:\Vendor\cardaq64.dll", true, PassThruRegistryView.Registry64),
            new PassThruRegistration("blank", "Missing library", "Vendor", "  ", false, PassThruRegistryView.Registry32),
            new PassThruRegistration("dup", "Openport duplicate", "Tactrix", @"C:\Vendor\op20pt32.dll", true, PassThruRegistryView.Registry64),
        };
        var found = J2534Drivers.DiscoverFrom(J2534AdapterKind.Installed, registrations, entry =>
        {
            var path = entry.FunctionLibrary?.Trim();
            if (string.IsNullOrWhiteSpace(path) || path.EndsWith("64.dll", StringComparison.OrdinalIgnoreCase))
                return null;
            return path;
        });

        Assert.Equal(["Openport 2.0", "CarDAQ-Plus · Drew Technologies"], found.Select(item => item.Name).ToArray());
        Assert.Equal(J2534AdapterKind.Tactrix, found[0].Kind);
        Assert.Equal(J2534AdapterKind.Installed, found[1].Kind);
        Assert.Equal(@"C:\Vendor\op20pt32.dll", found[0].LibraryPath);
        Assert.Equal(@"C:\Vendor\cardaq32.dll", found[1].LibraryPath);
        Assert.DoesNotContain(found, item => item.Name.Contains("64-bit", StringComparison.Ordinal));
        Assert.False(found[0].Experimental);
    }

    [Fact]
    public void empty_passthru_registry_reports_no_installed_device_and_keeps_other_adapters()
    {
        Assert.Empty(J2534Drivers.DiscoverFrom(J2534AdapterKind.Installed, [], _ => throw new InvalidOperationException("No registry entry should be resolved.")));
        Assert.Contains("No compatible J2534 devices", J2534Drivers.NoneInstalledMessage, StringComparison.Ordinal);
        Assert.Contains("ISO 15765", J2534Drivers.NoneInstalledMessage, StringComparison.Ordinal);
        Assert.Contains("other adapters remain available", J2534Drivers.NoneInstalledMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void openport_and_mongoose_are_chosen_from_the_installed_j2534_list()
    {
        var registrations = new[]
        {
            new PassThruRegistration("op", "Openport 2.0", "", @"C:\Vendor\op20pt32.dll", false, PassThruRegistryView.Registry32),
            new PassThruRegistration("cardaq", "CarDAQ-Plus", "Drew Technologies", @"C:\Vendor\cardaq32.dll", true, PassThruRegistryView.Registry32),
            new PassThruRegistration("mongoose", "Mongoose-Plus ISO/CAN3", "Drew Technologies", @"C:\Vendor\mongoose.dll", true, PassThruRegistryView.Registry32),
        };
        string? Identity(PassThruRegistration entry) => entry.FunctionLibrary;

        var installed = J2534Drivers.DiscoverFrom(J2534AdapterKind.Installed, registrations, Identity);
        var openport = Assert.Single(installed, item => item.LibraryPath.EndsWith("op20pt32.dll", StringComparison.OrdinalIgnoreCase));
        var mongoose = Assert.Single(installed, item => item.LibraryPath.EndsWith("mongoose.dll", StringComparison.OrdinalIgnoreCase));
        var other = Assert.Single(installed, item => item.LibraryPath.EndsWith("cardaq32.dll", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(J2534AdapterKind.Tactrix, openport.Kind);
        Assert.False(openport.Experimental);
        Assert.Equal(J2534AdapterKind.MongoosePlusIsoCan3, mongoose.Kind);
        Assert.True(mongoose.Experimental);
        Assert.Equal("Mongoose-Plus ISO/CAN3 (experimental)", mongoose.AdapterName);
        Assert.Equal(J2534AdapterKind.Installed, other.Kind);
        Assert.True(other.Experimental);
        Assert.Equal("CarDAQ-Plus · Drew Technologies (experimental)", other.ToString());
        Assert.Equal(J2534AdapterKind.Tactrix, Assert.Single(J2534Drivers.DiscoverFrom(J2534AdapterKind.Tactrix, registrations, Identity)).Kind);
        Assert.Equal(J2534AdapterKind.MongoosePlusIsoCan3, Assert.Single(J2534Drivers.DiscoverFrom(J2534AdapterKind.MongoosePlusIsoCan3, registrations, Identity)).Kind);
    }

    [Fact]
    public void unsupported_interfaces_cannot_fall_back_to_generic_programming()
    {
        var entries = new[]
        {
            new PassThruRegistration("other", "Other", "Vendor", @"C:\Vendor\other.dll", false, PassThruRegistryView.Registry32),
            new PassThruRegistration("mongoose", "Mongoose-Plus ISO/CAN3", "Vendor", @"C:\Vendor\mongoose.dll", false, PassThruRegistryView.Registry32),
            new PassThruRegistration("proxy", "Openport proxy", "Vendor", @"C:\Vendor\proxy.dll", false, PassThruRegistryView.Registry32),
            new PassThruRegistration("vendor", "Other", "Tactrix", @"C:\Vendor\other.dll", false, PassThruRegistryView.Registry64)
        };
        Assert.False(J2534Drivers.AcceptsRegistration(J2534AdapterKind.Installed, "Other", "Vendor", false));
        foreach (var kind in Enum.GetValues<J2534AdapterKind>())
            Assert.Empty(J2534Drivers.DiscoverFrom(kind, entries, entry => entry.FunctionLibrary));
        var proxy = entries[2] with { Iso15765 = true };
        var found = Assert.Single(J2534Drivers.DiscoverFrom(J2534AdapterKind.Installed, [proxy], e => e.FunctionLibrary));
        Assert.True(found.Experimental);
        Assert.Equal(J2534AdapterKind.Installed, found.Kind);
        Assert.Empty(J2534Drivers.DiscoverFrom(J2534AdapterKind.Tactrix, [proxy], e => e.FunctionLibrary));
    }

    [Fact]
    public void relative_library_is_not_resolved_against_the_working_directory()
        => Assert.Throws<ArgumentException>(() => J2534Drivers.CandidateLibraryPath("driver.dll", PassThruRegistryView.Registry32));

    [Fact]
    public void win_x86_resolver_uses_the_registered_32_bit_dll_and_does_not_copy_it()
    {
        using var dir = new TempDirectory();
        string i386 = Path.Combine(dir.Path, "vendor32.dll");
        string amd64 = Path.Combine(dir.Path, "vendor64.dll");
        File.WriteAllBytes(i386, MinimalPe(0x014C));
        File.WriteAllBytes(amd64, MinimalPe(0x8664));
        byte[] before = File.ReadAllBytes(i386);
        var registrations = new[]
        {
            new PassThruRegistration("a", "Device 32", "Vendor A", i386, true, PassThruRegistryView.Registry32),
            new PassThruRegistration("b", "Device 64", "Vendor B", amd64, true, PassThruRegistryView.Registry64),
            new PassThruRegistration("c", "System 64", "Vendor C", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "not-a-real-j2534.dll"), true, PassThruRegistryView.Registry64),
            new PassThruRegistration("d", "Not a library", "Vendor D", Path.Combine(dir.Path, "notes.txt"), false, PassThruRegistryView.Registry32),
        };
        File.WriteAllText(registrations[3].FunctionLibrary!, "not a dll");

        var found = J2534Drivers.DiscoverFrom(J2534AdapterKind.Installed, registrations, J2534Drivers.ResolveForWinX86);

        var only = Assert.Single(found);
        Assert.Equal(i386, only.LibraryPath);
        Assert.Equal("Device 32 · Vendor A", only.Name);
        Assert.Equal(before, File.ReadAllBytes(i386));
        Assert.Equal(3, Directory.GetFiles(dir.Path).Length);
        Assert.Null(J2534Drivers.ResolveForWinX86(registrations[1]));
        Assert.Null(J2534Drivers.ResolveForWinX86(registrations[2]));
    }

    [Fact]
    public void registry32_system_directory_is_inspected_as_the_32_bit_system_directory()
    {
        string registered = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "vendor32.dll");
        string adjusted = J2534Drivers.CandidateLibraryPath(registered, PassThruRegistryView.Registry32);
        if (Environment.Is64BitProcess)
            Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), adjusted, StringComparison.OrdinalIgnoreCase);
        else
            Assert.Equal(registered, adjusted, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(Path.GetFullPath(registered), J2534Drivers.CandidateLibraryPath(registered, PassThruRegistryView.Registry64), StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void programming_rechecks_registration_before_loading_a_generic_driver(bool gen2)
    {
        var driver = new J2534Driver("CarDAQ-Plus", Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dll"), J2534AdapterKind.Installed);
        var error = Assert.Throws<TransportException>(() => BenchFlashTransport.Create(driver, gen2));
        Assert.Contains("no longer registered", error.Message);
        Assert.DoesNotContain("Tactrix", error.Message, StringComparison.Ordinal);
    }

    private static byte[] MinimalPe(ushort machine)
    {
        var bytes = new byte[0x80];
        bytes[0] = 0x4D;
        bytes[1] = 0x5A;
        bytes[0x3C] = 0x40;
        bytes[0x40] = 0x50;
        bytes[0x41] = 0x45;
        bytes[0x44] = (byte)machine;
        bytes[0x45] = (byte)(machine >> 8);
        return bytes;
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = Directory.CreateTempSubdirectory("speedlink-j2534-").FullName;
        public string Path { get; }
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
