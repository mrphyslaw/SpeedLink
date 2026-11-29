using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace SpeedLink.Core;

public static class Gen2FlashDriver
{
    public const string Sha256 = "fc5c00b15bc5594ea6e8af7d934697b381fa7caf934526e97bb72916255b2468";
}

/// <summary>Gen 2 programming protocol. Never selected by the Gen 1 writer.</summary>
public static class Gen2FlashProtocol
{
    public const int DriverBase = 0x40008000, TransferBytes = 256;
    public static IReadOnlyList<(int Address, int Length)> Regions { get; } = Array.AsReadOnly(new[]
    {
        (0x4000, 0xC000), (0x10000, 0xC000), (0x20000, 0x10000), (0x30000, 0x10000),
        (0x40000, 0x20000), (0x60000, 0x20000), (0x80000, 0x20000), (0xA0000, 0x20000),
        (0xC0000, 0x20000), (0xE0000, 0x20000)
    });
    internal static bool Writable(int at, int length) => length > 0 && Regions.Any(r => at >= r.Address && (long)at + length <= r.Address + r.Length);
    public static ushort Crc16(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xFFFF;
        foreach (byte b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (int bit = 0; bit < 8; bit++) crc = (ushort)((crc << 1) ^ ((crc & 0x8000) != 0 ? 0x1021 : 0));
        }
        return crc;
    }
    internal static byte[] RangeRequest(byte service, int at, int length)
    {
        byte[] r = new byte[11]; r[0] = service; r[2] = 0x44;
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(3, 4), at);
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(7, 4), length);
        return r;
    }
    internal static byte[] EraseRequest(int at, int length)
    {
        byte[] r = new byte[12]; r[0] = 0x31; r[1] = 1; r[2] = 0xFF;
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(4, 4), at);
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(8, 4), length);
        return r;
    }
    public static void CheckRequest(ReadOnlySpan<byte> r)
    {
        bool valid = r.SequenceEqual(new byte[] { 9, 2 }) || r.SequenceEqual(new byte[] { 9, 4 }) ||
            r.SequenceEqual(new byte[] { 1, 12 }) || r.SequenceEqual(new byte[] { 0x10, 3 }) ||
            r.SequenceEqual(new byte[] { 0x10, 2 }) || r.SequenceEqual(new byte[] { 0x27, 1 }) || r.SequenceEqual(new byte[] { 0x27, 3 }) ||
            r.SequenceEqual(new byte[] { 0x22, 0xD1, 0 }) || r.SequenceEqual(new byte[] { 0x22, 0xF1, 0x62 }) ||
            r.Length == 5 && r[0] == 0x27 && r[1] is 2 or 4 ||
            r.SequenceEqual(new byte[] { 0x37 }) || r.SequenceEqual(new byte[] { 0x11, 1 }) ||
            r.SequenceEqual(Convert.FromHexString("3101030100000000")) || r.SequenceEqual(Convert.FromHexString("31010304")) ||
            r.Length is >= 10 and <= 258 && r[0] == 0x36 && (r.Length - 2) % 8 == 0;
        if (r.Length == 8 && r[0] == 0x23 && r[1] == 0x24)
        {
            uint at = BinaryPrimitives.ReadUInt32BigEndian(r.Slice(2, 4));
            uint count = BinaryPrimitives.ReadUInt16BigEndian(r[6..]);
            valid = count is > 0 and <= 1023 && (ulong)at + count <= RomInspector.RomSize;
        }
        if (r.Length == 11 && r[0] == 0x34 && r[1] == 0 && r[2] == 0x44)
        {
            int at = BinaryPrimitives.ReadInt32BigEndian(r.Slice(3, 4)), n = BinaryPrimitives.ReadInt32BigEndian(r[7..]);
            valid = at == DriverBase && n is >= 24 and <= 4096 && n % 8 == 0 || Regions.Contains((at, n));
        }
        if (r.Length == 12 && r[..4].SequenceEqual(new byte[] { 0x31, 1, 0xFF, 0 }))
            valid = Regions.Contains((BinaryPrimitives.ReadInt32BigEndian(r.Slice(4, 4)), BinaryPrimitives.ReadInt32BigEndian(r[8..])));
        if (!valid) throw new TransportException("Request is outside the Gen 2 programming protocol.");
    }
}

public sealed class Gen2FlashPlan
{
    internal readonly byte[] Image, Baseline, Driver;
    internal RomInspector Inspector { get; }
    public RomProfile Profile { get; }
    public EcuIdentity Identity { get; }
    public string ImageSha256 { get; }
    public string BackupSha256 { get; }
    public string DriverSha256 { get; }
    public int ChangedBytes { get; }
    public string BackupPath { get; }
    internal string Mode { get; }
    private Gen2FlashPlan(byte[] image, LoadedBackup backup, string path, byte[] driver, string driverHash, RomInspector inspector, TuningCodeGuard guard, string mode)
    {
        Image = image.ToArray(); Baseline = backup.Data.ToArray(); Driver = driver.ToArray(); Inspector = inspector;
        Mode = mode; BackupPath = Path.GetFullPath(path);
        Profile = inspector.ProfileFor(Baseline) ?? throw new InvalidDataException("The backup needs its bundled definition and ROM profile.");
        if (Profile.Family != "Gen2" || Profile.Identity is not ("L3ECEA000L3T6020" or "L3CGEE000L3T6060"))
            throw new InvalidDataException("Gen 2 programming supports only the analyzed L3ECEA000 and L3CGEE000 Gen 2 bootloader.");
        var definition = TuningDefinition.Known.Single(d => d.Identity == Profile.Identity);
        foreach (byte[] bytes in new[] { Image, Baseline })
        {
            var info = inspector.Inspect(bytes);
            if (!info.ProfileValid || info.ChecksumValid != true || !definition.Matches(bytes) || !guard.Matches(bytes, definition, Profile))
                throw new InvalidDataException("ROM identity, code guard, markers or native checksum is invalid.");
        }
        if (mode == "hardware" && RomInspector.Hash(Baseline.AsSpan(0x1C000, 0x4000)) != "74a84fe32f33c751edaa6ee525d543c529b07b989e812090850ad0288c5016e7")
            throw new InvalidDataException("The resident Gen 2 loader differs from the analyzed driver ABI.");
        foreach (var (at, count) in new[] { (0, 0x4000), (0x1C000, 0x4000) })
            if (!Image.AsSpan(at, count).SequenceEqual(Baseline.AsSpan(at, count)))
                throw new InvalidDataException("Both retained boot regions must match the original backup exactly.");
        byte[] editable = new byte[RomInspector.RomSize];
        foreach (var table in definition.Tables)
            if (table.Bits.Length == 0) editable.AsSpan(table.Address, table.End - table.Address).Fill(255);
            else foreach (int bit in table.Bits)
                editable[table.Address + (table.BigEndian ? table.Width - 1 - bit / 8 : bit / 8)] |= (byte)(1 << (bit % 8));
        editable.AsSpan(Profile.CorrectionAddress, 4).Fill(255);
        for (int i = 0; i < Image.Length; i++)
        {
            if (((Image[i] ^ Baseline[i]) & ~editable[i]) != 0)
                throw new InvalidDataException($"ROM changes undefined code or data at 0x{i:X6}.");
            if (Image[i] != Baseline[i]) ChangedBytes++;
        }
        Identity = BenchFlashPlan.ReadIdentity(backup.Manifest["identity"]!.AsObject(), mode);
        if (!MatchesCalibration(Identity.Calibration) || string.IsNullOrEmpty(Identity.VehicleIdentifier))
            throw new InvalidDataException("The original backup needs a matching calibration and vehicle identity.");
        ImageSha256 = RomInspector.Hash(Image); BackupSha256 = RomInspector.Hash(Baseline); DriverSha256 = RomInspector.Hash(Driver);
        if (DriverSha256 != driverHash || Driver.Length is < 24 or > 4096 || Driver.Length % 8 != 0 ||
            Driver[0] != 1 || Driver[2] != 255 || Driver[3] != 0x55)
            throw new InvalidDataException("The local RAM driver is missing, changed or malformed.");
        for (int i = 4; i <= 16; i += 4)
        {
            uint vector = BinaryPrimitives.ReadUInt32BigEndian(Driver.AsSpan(i, 4));
            if (vector % 4 != 0 || vector < Gen2FlashProtocol.DriverBase + 20 || vector >= Gen2FlashProtocol.DriverBase + Driver.Length)
                throw new InvalidDataException("RAM driver vectors must point inside the downloaded Book E image.");
        }
    }
    internal bool MatchesCalibration(string? id) => id == Profile.Calibration || id == Profile.Identity;
    internal bool MatchesLive(EcuIdentity id) => MatchesCalibration(id.Calibration) && Identity.MatchesVehicle(id);
    public static Gen2FlashPlan Load(string imagePath, string backupPath, byte[] driver, string driverSha256)
        => LoadCore(imagePath, backupPath, driver, driverSha256, new(), new(), "hardware");
    internal static Gen2FlashPlan LoadCore(string imagePath, string backupPath, byte[] driver, string driverSha256,
        RomInspector inspector, TuningCodeGuard guard, string mode)
    {
        var store = new BackupStore(); var backup = store.Load(backupPath, mode);
        var p = new Gen2FlashPlan(File.ReadAllBytes(imagePath), backup, backupPath, driver, driverSha256, inspector, guard, mode);
        JsonObject? identity = null;
        var journal = store.InspectJournal(Path.Combine(Path.GetDirectoryName(backupPath)!, "journal.jsonl"), rows =>
        {
            var identities = rows.Where(r => r["event"]?.GetValue<string>() == "identity").ToArray();
            if (identities.Length == 1) identity = identities[0]["details"]?["identity"] as JsonObject;
        });
        if (!journal.Valid || !journal.Complete || identity is null ||
            !BenchFlashPlan.ReadIdentity(identity, mode).MatchesVehicle(p.Identity))
            throw new InvalidDataException("Backup identity does not match its completed two-pass read journal.");
        return p;
    }
}

/// <summary>Gen 2 programming: full application, protected loader, exact ACK/CRC and full readback.</summary>
public sealed class Gen2FlashWorkflow
{
    private sealed class InlineProgress<T>(Action<T> action) : IProgress<T> { public void Report(T value) => action(value); }
    public BenchFlashStage Stage { get; private set; }
    public bool DestructiveRequestIssued { get; private set; }
    public int AcknowledgedBytes { get; private set; }
    public string? RunFolder { get; private set; }
    private bool used;
    private readonly Action<TimeSpan> resetWait;
    public Gen2FlashWorkflow(Action<TimeSpan>? resetWait = null) => this.resetWait = resetWait ?? Thread.Sleep;
    public BenchFlashResult Run(Gen2FlashPlan plan, Func<IBenchFlashTransport> factory, string vault,
        IProgress<BenchFlashProgress>? progress = null, CancellationToken cancellation = default)
        => Execute(plan, factory, vault, progress, cancellation, null, false, 0);

    public BenchFlashResult CheckDriver(Gen2FlashPlan plan, Func<IBenchFlashTransport> factory, string vault,
        IProgress<BenchFlashProgress>? progress = null, CancellationToken cancellation = default)
        => Execute(plan, factory, vault, progress, cancellation, null, true, 0);

    internal BenchFlashResult InterruptForQualification(Gen2FlashPlan plan, Func<IBenchFlashTransport> factory, string vault,
        int acknowledgedBlocks, IProgress<BenchFlashProgress>? progress = null)
        => Execute(plan, factory, vault, progress, default, null, false, acknowledgedBlocks);

    public BenchFlashResult Recover(Gen2RecoveryPlan recovery, Func<IBenchFlashTransport> factory, string vault,
        IProgress<BenchFlashProgress>? progress = null, CancellationToken cancellation = default)
        => Execute(recovery.Stock, factory, vault, progress, cancellation, recovery, false, 0);

    private BenchFlashResult Execute(Gen2FlashPlan plan, Func<IBenchFlashTransport> factory, string vault,
        IProgress<BenchFlashProgress>? progress, CancellationToken cancellation, Gen2RecoveryPlan? recovery, bool driverCheck, int interruptBlocks)
    {
        if (used) throw new InvalidOperationException("Each attempt needs a new workflow. Requests are never repeated.");
        used = true;
        var store = new BackupStore(); IBenchFlashTransport? link = null; OperationJournal? journal = null; bool reset = false;
        void Update(BenchFlashStage s, string text, double fraction, bool cancel)
        { Stage = s; progress?.Report(new(s, text, fraction, AcknowledgedBytes, cancel)); }
        byte[] Send(byte[] r)
        {
            Gen2FlashProtocol.CheckRequest(r);
            journal!.Append("request_issued", new() { ["stage"] = Stage.ToString(), ["service"] = r[0], ["bytes"] = r.Length, ["sha256"] = RomInspector.Hash(r) });
            var timer = Stopwatch.StartNew(); var result = link!.Exchange(r);
            journal.Append("response_received", new() { ["service"] = r[0], ["bytes"] = result.Length,
                ["sha256"] = RomInspector.Hash(result), ["elapsedMs"] = timer.Elapsed.TotalMilliseconds,
                ["responseHex"] = r[0] != 0x27 && result.Length <= 16 && r[0] != 0x23 ? Convert.ToHexString(result) : null });
            return result;
        }
        void Exact(byte[] r, byte[] expected)
        { if (!Send(r).AsSpan().SequenceEqual(expected)) throw new TransportException($"Unexpected Gen 2 acknowledgement during {Stage}. No request repeated."); }
        void Open()
        { link = factory(); if (link.Mode != plan.Mode) throw new TransportException("Transport/evidence mode mismatch."); link.Initialize(); }
        void Close()
        { var old = link; link = null; old?.Dispose(); if (old?.CloseWarning is string warning) throw new TransportException(warning); }
        void Voltage()
        { if (link!.BatteryMillivolts is < 12000 or > 15000) throw new TransportException("Supply must remain between 12.0 and 15.0 V."); }
        EcuIdentity Identify()
        {
            var id = ReadWorkflow.Identify(link!);
            if (!plan.MatchesLive(id)) throw new TransportException("The connected ECU does not match the verified backup's vehicle and calibration.");
            ReadWorkflow.CheckEngineStopped(link!); Voltage(); return id;
        }
        void ReadUnlock()
        {
            byte[] session = Send([0x10, 3]);
            if (session.Length != 6 || session[0] != 0x50 || session[1] != 3) throw new TransportException("Invalid Gen 2 read session response.");
            byte[] seed = Send([0x27, 3]);
            if (seed.Length != 5 || seed[0] != 0x67 || seed[1] != 3) throw new TransportException("Invalid Gen 2 read seed.");
            if (seed.AsSpan(2).IndexOfAnyExcept((byte)0) >= 0) Exact([0x27, 4, .. SecurityAccess.SeedKey(seed.AsSpan(2))], [0x67, 4]);
        }
        byte[] Read(int at, int n)
        {
            var reply = Send(ReadProtocol.For(plan.Identity).ReadRequest(at, n));
            if (reply.Length != n + 1 || reply[0] != 0x63) throw new TransportException("Incomplete Gen 2 ROM read.");
            return reply[1..];
        }
        void Transfer(int at, byte[] bytes, bool driver)
        {
            Exact(Gen2FlashProtocol.RangeRequest(0x34, at, bytes.Length), [0x74, 0x20, 1, 2]);
            byte counter = 1;
            for (int offset = 0; offset < bytes.Length; offset += Gen2FlashProtocol.TransferBytes)
            {
                if (!DestructiveRequestIssued) cancellation.ThrowIfCancellationRequested();
                int count = Math.Min(Gen2FlashProtocol.TransferBytes, bytes.Length - offset);
                Exact([0x36, counter, .. bytes.AsSpan(offset, count)], [0x76, counter]);
                counter = unchecked((byte)(counter + 1));
                if (!driver) AcknowledgedBytes += count;
                if (!driver && interruptBlocks > 0 && AcknowledgedBytes == interruptBlocks * Gen2FlashProtocol.TransferBytes)
                {
                    journal!.Append("qualification_interruption", new() { ["acknowledgedBytes"] = AcknowledgedBytes, ["allRegionsErasedFirst"] = true });
                    throw new Gen2QualificationInterruptedException("Planned host interruption after acknowledged program block " + interruptBlocks);
                }
                if (offset % 4096 == 0) Update(driver ? BenchFlashStage.Download : BenchFlashStage.Transfer,
                    driver ? "Loading Gen 2 RAM driver" : $"Writing 0x{at + offset:X6} · {AcknowledgedBytes:N0} bytes acknowledged",
                    driver ? .07 : .1 + .65 * AcknowledgedBytes / 0xF8000, !DestructiveRequestIssued);
            }
            ushort crc = Gen2FlashProtocol.Crc16(bytes);
            Exact([0x37], [0x77, (byte)(crc >> 8), (byte)crc]);
        }
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var operation = store.CreateOperation(vault, plan.Mode, recovery is null ? driverCheck ? "gen2_driver_check" : "gen2_flash" : "gen2_recovery");
            RunFolder = operation.Folder; journal = operation.Journal;
            DurableStorage.NewFile(store.FileSystem, Path.Combine(RunFolder, "intended-image.bin"), plan.Image);
            DurableStorage.NewFile(store.FileSystem, Path.Combine(RunFolder, "original-baseline.bin"), plan.Baseline);
            DurableStorage.NewJson(store.FileSystem, Path.Combine(RunFolder, "plan.json"), new { plan.ImageSha256, plan.BackupSha256, plan.DriverSha256,
                calibration = plan.Profile.Identity, plan.ChangedBytes, retainedRegions = new[] { "000000–003FFF", "01C000–01FFFF" }, requiresTwoReadbacks = true, readbackPasses = 2 });
            Update(BenchFlashStage.Preflight, recovery is null
                ? "Identify Gen 2 ECU, check RPM/supply and compare both retained boot regions"
                : "Confirm retained Gen 2 boot server and original recovery binding", 0, true);
            Open();
            if (recovery is null)
            {
            Identify(); ReadUnlock();
            foreach (var (start, length) in new[] { (0, 0x4000), (0x1C000, 0x4000) })
                for (int offset = 0; offset < length; offset += 1023)
                {
                    cancellation.ThrowIfCancellationRequested(); int count = Math.Min(1023, length - offset);
                    if (!Read(start + offset, count).AsSpan().SequenceEqual(plan.Baseline.AsSpan(start + offset, count)))
                        throw new TransportException("Retained boot bytes differ from this ECU's original backup. Nothing erased.");
                }
            if (!Read(plan.Profile.IdentityOffset, plan.Profile.Identity.Length).AsSpan().SequenceEqual(Encoding.ASCII.GetBytes(plan.Profile.Identity)))
                throw new TransportException("Exact live calibration differs from the backup. Nothing erased.");
            }
            else
            {
                foreach (byte[] probe in new byte[][] { [9,2], [9,4], [1,12] })
                {
                    try { Send(probe); throw new TransportException("The application still responds. Use the normal identified write path."); }
                    catch (NegativeResponseException error) when (error.Code == 0x11) { }
                }
                Exact([0x22,0xF1,0x62], [0x62,0xF1,0x62,4]);
                journal.Append("retained_boot_server_confirmed", new() { ["identifier"] = "F162", ["response"] = "62F16204" });
            }
            journal.Append("recovery_binding", new() { ["calibration"] = plan.Profile.Identity, ["backupSha256"] = plan.BackupSha256,
                ["driverSha256"] = plan.DriverSha256, ["vehicleIdentitySha256"] = BenchFlashPlan.HashVehicleIdentity(plan.Identity),
                ["bootSha256"] = RomInspector.Hash(plan.Baseline.AsSpan(0,0x4000)), ["residentSha256"] = RomInspector.Hash(plan.Baseline.AsSpan(0x1C000,0x4000)),
                ["priorJournalSha256"] = recovery?.PriorJournalSha256 });
            cancellation.ThrowIfCancellationRequested(); Voltage();
            Update(BenchFlashStage.ProgrammingSession, "Enter Gen 2 programming session", .05, true);
            Exact([0x10, 2], [0x50, 2, 0, 0x14, 1, 0x90]);
            Exact([0x22,0xD1,0], [0x62,0xD1,0,2]);
            byte[] bootSeed = Send([0x27, 1]);
            if (bootSeed.Length != 5 || bootSeed[0] != 0x67 || bootSeed[1] != 1) throw new TransportException("Invalid Gen 2 programming seed.");
            if (bootSeed.AsSpan(2).IndexOfAnyExcept((byte)0) >= 0) Exact([0x27, 2, .. SecurityAccess.Gen2ProgrammingKey(bootSeed.AsSpan(2))], [0x67, 2]);
            Transfer(Gen2FlashProtocol.DriverBase, plan.Driver, true);
            Exact(Convert.FromHexString("3101030100000000"), Convert.FromHexString("7101030110"));
            cancellation.ThrowIfCancellationRequested(); Voltage();
            if (driverCheck)
            {
                Exact([0x11,1], [0x51,1]); reset = true; Close(); resetWait(TimeSpan.FromSeconds(3)); Open(); Identify(); Close();
                journal.Append("completed", new() { ["driverInitialized"] = true, ["eraseIssued"] = false, ["applicationReconnected"] = true });
                Update(BenchFlashStage.Complete, "RAM driver initialized; no erase; normal application reconnected", 1, false);
                return new(RunFolder,null,plan.ImageSha256);
            }
            foreach (var (at, length) in Gen2FlashProtocol.Regions)
            {
                Update(BenchFlashStage.Erasing, $"Erase 0x{at:X6}–0x{at + length - 1:X6}; keep power and USB connected", .1 + .65 * AcknowledgedBytes / 0xF8000, false);
                journal.Append("destructive_boundary", new() { ["address"] = at, ["bytes"] = length });
                DestructiveRequestIssued = true;
                Exact(Gen2FlashProtocol.EraseRequest(at, length), Convert.FromHexString("7101FF0010"));
            }
            journal.Append("application_erased", new() { ["regions"] = Gen2FlashProtocol.Regions.Count, ["bootMarkersRemainInvalidUntilTransferCompletes"] = true });
            foreach (var (at, length) in Gen2FlashProtocol.Regions)
            {
                Transfer(at, plan.Image.AsSpan(at, length).ToArray(), false);
                journal.Append("region_verified_crc16", new() { ["address"] = at, ["bytes"] = length, ["acknowledgedBytes"] = AcknowledgedBytes });
            }
            Update(BenchFlashStage.Finalizing, "Check native application validity", .76, false);
            Exact(Convert.FromHexString("31010304"), Convert.FromHexString("710103041002"));
            Update(BenchFlashStage.Resetting, "Reset Gen 2 ECU", .77, false); Exact([0x11, 1], [0x51, 1]); reset = true;
            Close(); resetWait(TimeSpan.FromSeconds(3));
            Update(BenchFlashStage.Reconnecting, "Reconnect and confirm vehicle/calibration", .78, false);
            Open(); var id = Identify();
            Update(BenchFlashStage.Readback, "Compare two complete readbacks with the intended image", .8, true);
            var result = new ReadWorkflow(store, plan.Inspector).ReadBackup(link!, id, Path.Combine(RunFolder, "readback"),
                new InlineProgress<ReadProgress>(p => Update(BenchFlashStage.Readback, p.Message, .8 + .19 * p.Fraction, true)), cancellation);
            if (!store.Load(result.Path, plan.Mode).Data.AsSpan().SequenceEqual(plan.Image)) throw new TransportException("Full readback differs from the intended image.");
            Close();
            journal.Append("completed", new() { ["sha256"] = plan.ImageSha256, ["readbackPasses"] = 2, ["verified"] = true, ["readback"] = result.Path });
            Update(BenchFlashStage.Complete, "Gen 2 write matched two complete readbacks", 1, false);
            return new(RunFolder, result.Path, plan.ImageSha256);
        }
        catch (Exception error)
        {
            Update(DestructiveRequestIssued ? reset ? BenchFlashStage.VerificationRequired : BenchFlashStage.RecoveryRequired : BenchFlashStage.Failed,
                error.Message, 0, false);
            journal?.RecordStopped(new() { ["stage"] = Stage.ToString(), ["error"] = error.Message, ["destructiveRequestIssued"] = DestructiveRequestIssued,
                ["acknowledgedBytes"] = AcknowledgedBytes, ["requestRetried"] = false });
            throw;
        }
        finally { try { link?.Dispose(); } finally { journal?.Dispose(); } }
    }
}

internal sealed class Gen2QualificationInterruptedException(string message) : Exception(message);
