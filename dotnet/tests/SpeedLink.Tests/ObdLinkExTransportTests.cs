using System.Globalization;
using System.Text;
using SpeedLink.Core;

namespace SpeedLink.Tests;

public class ObdLinkExTransportTests
{
    [Theory]
    [InlineData("OBDLink EX r1.0", "STN2230 v5.8.1", 115200)]
    [InlineData("OBDLink EX r2.0.0", "STN2231 v5.11.4", 115200)]
    [InlineData("OBDLink EX r2.7.1", "STN2232 v5.13.1", 2000000)]
    public void IdentifiesExAtStartupOrRetainedBaudAndRestoresOnClose(string hardware, string firmware, int deviceBaud)
    {
        using var serial = new ExSerial { Hardware = hardware, Firmware = firmware, DeviceBaud = deviceBaud };
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());
        link.Initialize();
        Assert.Contains(hardware, link.Adapter);
        Assert.Contains(firmware, link.Adapter);
        Assert.Equal(2000000, link.Baud);
        Assert.DoesNotContain("VTI", serial.Commands);
        Assert.Empty(serial.Requests);
        link.Dispose();
        Assert.Equal(115200, serial.DeviceBaud);
        Assert.Null(link.CloseWarning);
        Assert.False(serial.IsOpen);
    }

    [Fact]
    public void ProbesDefaultThenTransferThenFallbackBaudWithoutAUserSetting()
    {
        using var serial = new ExSerial { DeviceBaud = 0 };
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());

        var error = Assert.Throws<TransportException>(link.Initialize);

        Assert.Contains("Check the USB connection, adapter power and selected COM port", error.Message);
        Assert.Equal(
        [
            (StnReadTransport.DefaultBaud, "STDI"),
            (StnReadTransport.TransferBaud, "STDI"),
            (StnReadTransport.FallbackBaud, "STDI")
        ], serial.Writes);
        Assert.True(link.Failed);
        Assert.False(link.Ready);
    }

    [Fact]
    public void RecoversAnAdapterLeftAt500000AndRaisesTo2Mbps()
    {
        using var serial = new ExSerial { DeviceBaud = StnReadTransport.FallbackBaud };
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());

        link.Initialize();

        Assert.True(link.Ready);
        Assert.Equal(StnReadTransport.TransferBaud, link.Baud);
        Assert.Equal(
        [
            (StnReadTransport.DefaultBaud, "STDI"),
            (StnReadTransport.TransferBaud, "STDI"),
            (StnReadTransport.FallbackBaud, "STDI")
        ], serial.Writes.Take(3));
        Assert.Contains("STSBR 2000000", serial.Commands);
        link.Dispose();
        Assert.Equal(StnReadTransport.DefaultBaud, serial.DeviceBaud);
        Assert.Null(link.CloseWarning);
    }

    [Fact]
    public void RaisesUsbBaudTo2MbpsAfterIdentityAndProtocolSetup()
    {
        using var serial = new ExSerial();
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());

        link.Initialize();

        Assert.True(link.Ready);
        Assert.Equal(StnReadTransport.TransferBaud, link.Baud);
        Assert.Equal(StnReadTransport.DefaultBaud, serial.Writes[0].Baud);
        Assert.Equal("STDI", serial.Writes[0].Command);
        int setup = serial.Commands.IndexOf("STCSEGR1");
        int raise = serial.Commands.IndexOf("STSBR 2000000");
        Assert.True(setup >= 0 && raise > setup);
        Assert.DoesNotContain("STSBR 500000", serial.Commands);
    }

    [Fact]
    public void FallsBackTo500000WhenThe2MbpsSwitchFailsAndTheAdapterStillAnswers()
    {
        using var serial = new ExSerial { RejectedBauds = { StnReadTransport.TransferBaud } };
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());

        link.Initialize();

        Assert.True(link.Ready);
        Assert.Equal(StnReadTransport.FallbackBaud, link.Baud);
        Assert.Contains("STSBR 2000000", serial.Commands);
        Assert.Contains("STSBR 500000", serial.Commands);
        link.Dispose();
        Assert.Equal(StnReadTransport.DefaultBaud, serial.DeviceBaud);
        Assert.Null(link.CloseWarning);
    }

    [Fact]
    public void Restores115200OnACleanCloseAfterFallbackBaud()
    {
        using var serial = new ExSerial { RejectedBauds = { StnReadTransport.TransferBaud } };
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());
        link.Initialize();
        Assert.Equal(StnReadTransport.FallbackBaud, serial.DeviceBaud);

        link.Dispose();

        Assert.Equal(StnReadTransport.DefaultBaud, serial.DeviceBaud);
        Assert.Contains("STSBR 115200", serial.Commands);
        Assert.Null(link.CloseWarning);
        Assert.False(serial.IsOpen);
    }

    [Theory]
    [InlineData("OBDLink SX r1.0.0", "STN2232 v5.13.1")]
    [InlineData("OBDLink EX r2.7.1", "STN2256 v5.13.1")]
    public void RejectsUnexpectedHardwareOrFirmwareBeforeConfiguringCan(string hardware, string firmware)
    {
        using var serial = new ExSerial { Hardware = hardware, Firmware = firmware };
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());
        Assert.Throws<TransportException>(link.Initialize);
        Assert.DoesNotContain("ATSP6", serial.Commands);
        Assert.Empty(serial.Requests);
    }

    [Fact]
    public void DiagnosticsLoggingAndFullSizeReadUseTheSameSerialSession()
    {
        byte[] read = [0x63, .. Enumerable.Range(0, 3968).Select(value => (byte)value)];
        using var serial = new ExSerial
        {
            Reply = request => request[0] switch
            {
                0x03 => "4300\r>",
                0x22 => "62000C1F40\r",
                0x23 => Convert.ToHexString(read) + "\r>",
                _ => throw new InvalidOperationException()
            }
        };
        using var link = new StnReadTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock());
        link.Initialize();
        Assert.Equal(Convert.FromHexString("4300"), link.ExchangeObd([0x03]));
        Assert.Equal(Convert.FromHexString("62000C1F40"), link.ExchangeLogger([0x22, 0, 12], 5));
        Assert.Contains("!", serial.Commands);
        Assert.Equal(read, link.Exchange([0x23, 0, 0, 0, 0, 0x0F, 0x80]));
        Assert.Equal(3, serial.Requests.Count);
    }

    [Theory]
    [InlineData(false, 3969, "76")]
    [InlineData(true, 258, "7601")]
    public void SendsCompleteProgrammingBlockAndWaitsForFinalAcknowledgement(bool gen2, int size, string ack)
    {
        var block = Enumerable.Range(0, size).Select(value => (byte)value).ToArray();
        block[0] = 0x36;
        using var serial = new ExSerial { Reply = request => "7F3678\r" + ack + "\r" };
        using var link = new StnFlashTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock(), gen2);
        link.Initialize();
        Assert.Equal(12500, link.BatteryMillivolts);
        Assert.Equal(Convert.FromHexString(ack), link.Exchange(block));
        Assert.Equal(block, Assert.Single(serial.Requests));
        Assert.Contains("!", serial.Commands);
    }

    [Theory]
    [InlineData("CAN ERROR\r>")]
    [InlineData("7F3678\r>")]
    [InlineData("")]
    public void UncertainProgrammingReplyDoesNotRetransmit(string reply)
    {
        using var serial = new ExSerial { Reply = _ => reply };
        using var link = new StnFlashTransport(serial, SerialAdapterModel.ObdLinkEx, new TestClock(), gen2LocalTest: true);
        link.Initialize();
        byte[] block = [0x36, 1, 0, 1, 2, 3, 4, 5, 6, 7];
        Assert.Throws<TransportException>(() => link.Exchange(block));
        Assert.Throws<TransportException>(() => link.Exchange(block));
        Assert.Equal(block, Assert.Single(serial.Requests));
    }

    private sealed class ExSerial : ISerialConnection
    {
        private readonly Queue<byte> input = new();
        private int? payloadSize;
        private bool echo = true;
        public string Hardware { get; init; } = "OBDLink EX r2.7.1";
        public string Firmware { get; init; } = "STN2232 v5.13.1";
        public Func<byte[], string> Reply { get; init; } = _ => throw new InvalidOperationException("Unexpected ECU request.");
        public List<string> Commands { get; } = new();
        public List<(int Baud, string Command)> Writes { get; } = new();
        public List<byte[]> Requests { get; } = new();
        public HashSet<int> RejectedBauds { get; } = new();
        public int DeviceBaud { get; set; } = 115200;
        public int BaudRate { get; set; } = 115200;
        public int BytesToRead => input.Count;
        public bool IsOpen { get; private set; } = true;

        public int Write(byte[] data)
        {
            string command = Encoding.ASCII.GetString(data).TrimEnd('\r');
            Writes.Add((BaudRate, command));
            if (BaudRate != DeviceBaud) return data.Length;
            if (payloadSize is int size)
            {
                var bytes = Convert.FromHexString(command);
                Assert.Equal(size, bytes.Length);
                payloadSize = null;
                Requests.Add(bytes);
                Enqueue(Reply(bytes));
                return data.Length;
            }
            Commands.Add(command);
            if (command == "!") Enqueue("STOPPED\r>");
            else if (command.StartsWith("STPX L:", StringComparison.Ordinal))
            {
                payloadSize = int.Parse(command.AsSpan(7, command.IndexOf(',') - 7), CultureInfo.InvariantCulture);
                Enqueue("DATA>");
            }
            else if (command.StartsWith("STSBR ", StringComparison.Ordinal))
            {
                int requested = int.Parse(command.AsSpan(6), CultureInfo.InvariantCulture);
                if (RejectedBauds.Contains(requested))
                    Enqueue("?\r");
                else
                {
                    DeviceBaud = requested;
                    Enqueue("OK\r");
                }
            }
            else
            {
                if (echo) Enqueue(command + "\r");
                Enqueue(command switch
                {
                    "STDI" => Hardware + "\r>",
                    "STI" => Firmware + "\r>",
                    "ATRV" => "12.5V\r>",
                    _ => "OK\r>"
                });
                if (command == "ATE0") echo = false;
            }
            return data.Length;
        }
        private void Enqueue(string text)
        {
            foreach (byte value in Encoding.ASCII.GetBytes(text)) input.Enqueue(value);
        }
        public int Read(byte[] buffer, int offset, int count)
        {
            int read = 0;
            while (read < Math.Min(count, 64) && input.TryDequeue(out byte next)) buffer[offset + read++] = next;
            return read;
        }
        public void Flush() { }
        public void DiscardInput() => input.Clear();
        public void Dispose() => IsOpen = false;
    }
}
