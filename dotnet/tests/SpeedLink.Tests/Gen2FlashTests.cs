using System.Buffers.Binary;
using System.Text;
using SpeedLink.Core;

namespace SpeedLink.Tests;

public sealed class Gen2FlashTests
{
    private static RomProfile Profile => Fixture.Profiles.Single(p => p.Calibration == "L3ECEA000");
    private sealed class InlineProgress(Action<BenchFlashProgress> report):IProgress<BenchFlashProgress>{public void Report(BenchFlashProgress value)=>report(value);}
    [Fact]
    public void CancellingReadbackKeepsTheWrittenImageAndRequiresVerification()
    {
        using var folder=new TempFolder();var plan=Plan(folder);var state=new State(plan.Baseline);
        using var cancel=new CancellationTokenSource();var flow=new Gen2FlashWorkflow(_=>{});
        var progress=new InlineProgress(p=>{if(p.Stage==BenchFlashStage.Readback)cancel.Cancel();});
        Assert.Throws<OperationCanceledException>(()=>flow.Run(plan,state.Open,Path.Combine(folder.Path,"run"),progress,cancel.Token));
        Assert.Equal(BenchFlashStage.VerificationRequired,flow.Stage);
        Assert.Equal(10,state.Erases);Assert.Equal(1,state.Resets);Assert.Equal(plan.Image,state.Memory);
        Assert.Equal(0xF8000,flow.AcknowledgedBytes);
    }
    [Fact]
    public void NativeBootSecurityAndCrcUseIndependentKnownVectors()
    {
        Assert.Equal("4D1A57", Convert.ToHexString(SecurityAccess.Gen2ProgrammingKey(Convert.FromHexString("773D0D"))));
        Assert.Equal(0x29B1, Gen2FlashProtocol.Crc16("123456789"u8));
        Assert.NotEqual(SecurityAccess.SeedKey([0x77, 0x3D, 0x0D]), SecurityAccess.Gen2ProgrammingKey([0x77, 0x3D, 0x0D]));
    }
    [Theory]
    [InlineData("1085")] [InlineData("B100B200")] [InlineData("2705")]
    [InlineData("3101FF000000000000004000")] [InlineData("3101FF000001C00000004000")]
    [InlineData("3400440001C00000004000")] [InlineData("3400444000800000001008")]
    [InlineData("2324400000000001")] [InlineData("3D000040000001AA")]
    public void Gen2PermitRejectsGen1PacketsProtectedRegionsAndOtherWrites(string hex)
        => Assert.Throws<TransportException>(() => Gen2FlashProtocol.CheckRequest(Convert.FromHexString(hex)));
    [Fact]
    public void Gen1AndReadOnlyPermitsDoNotAcquireGen2Programming()
    {
        byte[] erase = Convert.FromHexString("3101FF00000040000000C000");
        Gen2FlashProtocol.CheckRequest(erase);
        Assert.Throws<TransportException>(() => BenchRequestPermit.CheckRequest(erase));
        Assert.Throws<TransportException>(() => DiagnosticProtocol.CheckReadOnly(erase, 3968));
        var permit = BenchRequestPermit.ForGen2LocalTest(); permit.Prepare(erase); permit.Consume(erase);
        Assert.Throws<TransportException>(() => permit.Consume(erase));
        Assert.Equal(0xF8000, Gen2FlashProtocol.Regions.Sum(r => r.Length));
        Assert.All(Gen2FlashProtocol.Regions, r => Assert.True(r.Address >= 0x4000 && (r.Address+r.Length <= 0x1C000 || r.Address >= 0x20000)));
    }
    private static Gen2FlashPlan Plan(TempFolder folder)
    {
        byte[] data = Fixture.Image(Profile); string source = Path.Combine(folder.Path, "stock.bin"); File.WriteAllBytes(source, data);
        using var reader = new TestEcu(data) { FamilyOverride = ReadFamily.Gen2 };
        string backup = Fixture.Reader().ReadBackup(reader, ReadWorkflow.Identify(reader), Path.Combine(folder.Path, "backup")).Path;
        byte[] driver = new byte[32]; driver[0] = 1; driver[2] = 255; driver[3] = 0x55;
        for (int i = 4; i <= 16; i += 4) BinaryPrimitives.WriteInt32BigEndian(driver.AsSpan(i, 4), 0x40008014);
        return Gen2FlashPlan.LoadCore(source, backup, driver, RomInspector.Hash(driver), Fixture.Inspector(), Fixture.TuningGuard, "simulator");
    }
    private sealed class State(byte[] image)
    {
        public byte[] Memory = image.ToArray();
        public List<byte[]> Requests = [];
        public Func<byte[], byte[], byte[]>? Fault;
        public int Erases, Resets, Voltage = 13000;
        public bool BootOnly;
        public Peer Open() => new(this);
    }
    private sealed class Peer(State state) : IBenchFlashTransport
    {
        private readonly TestEcu reader = new(state.Memory) { FamilyOverride = ReadFamily.Gen2 };
        private int cursor, length, received; private byte counter;
        private byte[]? driver;
        public string Mode => "simulator";
        public string Adapter => "OFFLINE GEN 2 MODEL — no hardware I/O";
        public int ReadChunkSize => 1023;
        public bool ReadAttempted { get; set; }
        public int BatteryMillivolts => state.Voltage;
        public string? CloseWarning => null;
        public void Initialize() { }
        public byte[] Exchange(byte[] request)
        {
            Gen2FlashProtocol.CheckRequest(request); state.Requests.Add(request.ToArray()); byte[] response;
            string hex = Convert.ToHexString(request);
            if (state.BootOnly && hex is "0902" or "0904" or "010C") throw new NegativeResponseException(request[0],0x11);
            if (hex == "22D100") response = [0x62,0xD1,0,2];
            else if (hex == "22F162") response = [0x62,0xF1,0x62,4];
            else if (hex == "1002") response = [0x50, 2, 0, 0x14, 1, 0x90];
            else if (hex == "2701") response = [0x67, 1, 0x77, 0x3D, 0x0D];
            else if (hex == "27024D1A57") response = [0x67, 2];
            else if (hex == "3101030100000000") response = [0x71, 1, 3, 1, 0x10];
            else if (request[0] == 0x31 && request[2] == 0xFF)
            {
                int at = BinaryPrimitives.ReadInt32BigEndian(request.AsSpan(4, 4)), n = BinaryPrimitives.ReadInt32BigEndian(request.AsSpan(8, 4));
                Assert.Contains((at,n), Gen2FlashProtocol.Regions); state.Memory.AsSpan(at,n).Fill(255); state.Erases++; response = [0x71,1,255,0,0x10];
            }
            else if (request[0] == 0x34)
            {
                cursor = BinaryPrimitives.ReadInt32BigEndian(request.AsSpan(3,4)); length = BinaryPrimitives.ReadInt32BigEndian(request.AsSpan(7,4));
                received = 0; counter = 1; driver = cursor == Gen2FlashProtocol.DriverBase ? new byte[length] : null; response = [0x74,0x20,1,2];
            }
            else if (request[0] == 0x36)
            {
                Assert.Equal(counter, request[1]); int n = request.Length - 2; Assert.InRange(n,8,256); Assert.True(received+n <= length);
                request.AsSpan(2).CopyTo(driver is not null ? driver.AsSpan(received,n) : state.Memory.AsSpan(cursor+received,n));
                received += n; response = [0x76,counter]; counter = unchecked((byte)(counter+1));
            }
            else if (hex == "37")
            {
                Assert.Equal(length,received); ushort crc = Gen2FlashProtocol.Crc16(driver is not null ? driver : state.Memory.AsSpan(cursor,length));
                response = [0x77,(byte)(crc>>8),(byte)crc];
            }
            else if (hex == "31010304") response = [0x71,1,3,4,0x10,2];
            else if (hex == "1101") { state.Resets++; state.BootOnly=false; response = [0x51,1]; }
            else response = reader.Exchange(request);
            return state.Fault?.Invoke(request,response) ?? response;
        }
        public void Dispose() => reader.Dispose();
    }
    [Fact]
    public void WholeStockWriteWrapsCountersRetainsBothBootAreasAndVerifiesTwoReads()
    {
        using var folder = new TempFolder(); var plan = Plan(folder); var state = new State(plan.Baseline);
        var workflow = new Gen2FlashWorkflow(_ => { }); var result = workflow.Run(plan,state.Open,Path.Combine(folder.Path,"run"));
        Assert.Equal(BenchFlashStage.Complete,workflow.Stage); Assert.Equal(10,state.Erases); Assert.Equal(1,state.Resets);
        Assert.Equal(plan.Image,state.Memory); Assert.Equal(plan.Image,File.ReadAllBytes(result.Readback!));
        Assert.Equal(0xF8000,workflow.AcknowledgedBytes);
        Assert.Contains(state.Requests,r => r[0] == 0x36 && r[1] == 0);
        int firstProgram = state.Requests.FindIndex(r => r[0] == 0x34 && BinaryPrimitives.ReadInt32BigEndian(r.AsSpan(3,4)) == 0x4000);
        Assert.Equal(10,state.Requests.Take(firstProgram).Count(r=>r[0]==0x31&&r[2]==0xFF));
        Assert.Equal(2*1026+34+1,state.Requests.Count(r=>r[0]==0x23));
    }
    [Theory]
    [InlineData("driver_ack")] [InlineData("init")] [InlineData("identity")] [InlineData("voltage")]
    public void PreflightFailuresNeverEraseOrReset(string fault)
    {
        using var folder = new TempFolder(); var plan = Plan(folder); var state = new State(plan.Baseline);
        if(fault=="voltage")state.Voltage=11000;
        state.Fault=(r,s)=>fault switch { "driver_ack" when r[0]==0x36=>[0x76,9], "init" when Convert.ToHexString(r)=="3101030100000000"=>[0x71,1,3,1,0x11],
            "identity" when r.AsSpan().SequenceEqual(new byte[]{9,4})=>[0x49,4,1,..Encoding.ASCII.GetBytes("L3CGEE000")], _=>s };
        Assert.Throws<TransportException>(()=>new Gen2FlashWorkflow(_=>{}).Run(plan,state.Open,Path.Combine(folder.Path,"run")));
        Assert.Equal(0,state.Erases);Assert.Equal(0,state.Resets);Assert.Equal(plan.Baseline,state.Memory);
    }
    [Theory]
    [InlineData("erase_ack")] [InlineData("counter")] [InlineData("crc")]
    public void UncertainWritesNeverRetryOrContinueToAnotherRegion(string fault)
    {
        using var folder=new TempFolder();var plan=Plan(folder);var state=new State(plan.Baseline);var workflow=new Gen2FlashWorkflow(_=>{});
        state.Fault=(r,s)=>state.Erases==0?s:fault switch { "erase_ack" when r[0]==0x31=>[0x71,1,255,0,0x11],
            "counter" when r[0]==0x36=>[0x76,99], "crc" when r[0]==0x37=>[0x77,0,0], _=>s };
        Assert.Throws<TransportException>(()=>workflow.Run(plan,state.Open,Path.Combine(folder.Path,"run")));
        Assert.Equal(fault=="erase_ack"?1:10,state.Erases);Assert.Equal(0,state.Resets);Assert.Equal(BenchFlashStage.RecoveryRequired,workflow.Stage);
        Assert.Equal(plan.Baseline.AsSpan(0,0x4000).ToArray(),state.Memory.AsSpan(0,0x4000).ToArray());
        Assert.Equal(plan.Baseline.AsSpan(0x1C000,0x4000).ToArray(),state.Memory.AsSpan(0x1C000,0x4000).ToArray());
    }
    [Fact]
    public void DriverQualificationNeverErasesAndReturnsToNormalApplication()
    {
        using var folder=new TempFolder();var plan=Plan(folder);var state=new State(plan.Baseline);var flow=new Gen2FlashWorkflow(_=>{});
        flow.CheckDriver(plan,state.Open,Path.Combine(folder.Path,"check"));
        Assert.Equal(0,state.Erases);Assert.Equal(1,state.Resets);Assert.Equal(plan.Image,state.Memory);
    }
    [Fact]
    public void InterruptedTransferRetainsInvalidMarkersAndFreshRecoveryRestoresWholeStock()
    {
        using var folder=new TempFolder();var plan=Plan(folder);var state=new State(plan.Baseline);var interrupted=new Gen2FlashWorkflow(_=>{});
        Assert.Throws<Gen2QualificationInterruptedException>(()=>interrupted.InterruptForQualification(plan,state.Open,Path.Combine(folder.Path,"interrupt"),1));
        Assert.Equal(10,state.Erases);Assert.Equal(256,interrupted.AcknowledgedBytes);Assert.Equal(0,state.Resets);
        Assert.Equal(0xFFFF,BinaryPrimitives.ReadUInt16BigEndian(state.Memory.AsSpan(0xFFFFE,2)));
        var recovery=Gen2RecoveryPlan.LoadCore(Path.Combine(interrupted.RunFolder!,"journal.jsonl"),plan);
        state.BootOnly=true;var restored=new Gen2FlashWorkflow(_=>{});
        var result=restored.Recover(recovery,state.Open,Path.Combine(folder.Path,"recovery"));
        Assert.Equal(BenchFlashStage.Complete,restored.Stage);Assert.Equal(plan.Image,state.Memory);Assert.Equal(plan.Image,File.ReadAllBytes(result.Readback!));
    }
    [Fact]
    public void RecoveryRefusesARespondingApplicationBeforeAnyNewErase()
    {
        using var folder=new TempFolder();var plan=Plan(folder);var state=new State(plan.Baseline);var first=new Gen2FlashWorkflow(_=>{});
        Assert.Throws<Gen2QualificationInterruptedException>(()=>first.InterruptForQualification(plan,state.Open,Path.Combine(folder.Path,"interrupt"),1));
        var recovery=Gen2RecoveryPlan.LoadCore(Path.Combine(first.RunFolder!,"journal.jsonl"),plan);int erased=state.Erases;
        Assert.Throws<TransportException>(()=>new Gen2FlashWorkflow(_=>{}).Recover(recovery,state.Open,Path.Combine(folder.Path,"recover")));
        Assert.Equal(erased,state.Erases);
    }
}
