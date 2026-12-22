using System.Threading.Channels;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Link;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.Tests;

public class SessionTests
{
    private static readonly SessionOptions Fast = new()
    {
        SettleDelay = TimeSpan.Zero,
        ReplyTimeout = TimeSpan.FromMilliseconds(500),
        AckTimeout = TimeSpan.FromMilliseconds(200),
    };

    private static readonly DeviceConnectionOptions FastConnection = new()
    {
        OpenAttemptDelays = [TimeSpan.Zero],
        ReconnectDelays = [TimeSpan.FromMilliseconds(50)],
        Session = Fast,
    };

    [Fact]
    public async Task Handshake_Gen2_ReadsProtocolCapabilitiesAndIdentity()
    {
        var device = SimulatedProfiles.SpeakerGen2("ULT FIELD 7");
        await using var session = new DeviceSession(device.Connect(), null, "test", Fast);

        await session.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(SessionState.Operational, session.State);
        Assert.Equal(ProtocolGeneration.Gen2, session.Generation);
        Assert.True(session.Capabilities.IsKnown);
        Assert.True(session.Capabilities.Has(ControlTable.Table1, 0x54));
        Assert.True(session.Capabilities.Has(ControlTable.Table2, 0xFC));
        Assert.Equal("ULT FIELD 7", session.Identity.ModelName);
        Assert.Equal("3000", session.Identity.FirmwareVersion);
        Assert.Equal((byte)0x11, session.Identity.Series);
    }

    [Fact]
    public async Task Handshake_Gen1_DetectedFromShortProtocolReply()
    {
        var device = SimulatedProfiles.OverEarGen1("WH-1000XM4");
        await using var session = new DeviceSession(device.Connect(), ProtocolGeneration.Gen2, "test", Fast);

        await session.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ProtocolGeneration.Gen1, session.Generation);
        Assert.True(session.Capabilities.Has(ControlTable.Table1, 0x62));
        Assert.DoesNotContain(device.Received, m => m.Table == ControlTable.Table2 && m.Id == 0x06);
    }

    [Fact]
    public async Task Handshake_SilentDeviceFails()
    {
        var device = SimulatedProfiles.SpeakerGen2("x");
        device.Silent = true;
        await using var session = new DeviceSession(device.Connect(), null, "test", Fast);

        await Assert.ThrowsAsync<SessionException>(() => session.InitializeAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Settings_GenericSetNotifiesNewValue()
    {
        var device = SimulatedProfiles.SpeakerGen2("ULT FIELD 7");
        await using var session = new DeviceSession(device.Connect(), null, "test", Fast);
        await session.InitializeAsync(TestContext.Current.CancellationToken);
        var lighting = new SettingAddress(ControlTable.Table2, 0xF0, 0x0E);

        var notification = await session.RequestAsync(lighting.Table, lighting.Build(Operation.ParameterSet, 0x05),
            m => lighting.Matches(m, Operation.ParameterNotify), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(notification);
        Assert.Equal(0x05, notification[2]);
    }

    [Fact]
    public async Task Link_ResendsWhenAcknowledgementIsLost()
    {
        var transport = new DropFirstWriteTransport();
        await using var link = new FrameLink(transport, "test", TimeSpan.FromMilliseconds(100));
        link.Start();

        bool acknowledged = await link.SendAsync(FrameType.ControlTable1, [0x00, 0x00], TestContext.Current.CancellationToken);

        Assert.True(acknowledged);
        Assert.Equal(2, transport.Writes);
    }

    [Fact]
    public async Task Connection_ReconnectsAfterDeviceDropsChannel()
    {
        await SingleThreadContext.RunAsync(async () =>
        {
            var endpoint = new SimulatedEndpoint("ULT FIELD 7", SimulatedProfiles.SpeakerGen2("ULT FIELD 7"));
            await using var connection = new DeviceConnection(endpoint, FastConnection);
            var states = new List<ConnectionState>();
            connection.StateChanged += (_, s) => states.Add(s);

            await connection.ConnectAsync();
            Assert.Equal(ConnectionState.Connected, connection.State);

            endpoint.Device.CloseChannel();
            await WaitUntil(() => states.Count(s => s == ConnectionState.Connected) == 2);

            Assert.Contains(ConnectionState.Failed, states);
            Assert.Equal(ConnectionState.Connected, connection.State);
        });
    }

    [Fact]
    public async Task Connection_FollowsBluetoothLink()
    {
        await SingleThreadContext.RunAsync(async () =>
        {
            var endpoint = new SimulatedEndpoint("WH-1000XM5", SimulatedProfiles.OverEarGen2("WH-1000XM5"), connected: false);
            await using var connection = new DeviceConnection(endpoint, FastConnection);
            connection.Start();
            Assert.Equal(ConnectionState.Disconnected, connection.State);

            endpoint.SetConnected(true);
            await WaitUntil(() => connection.State == ConnectionState.Connected);

            endpoint.SetConnected(false);
            await WaitUntil(() => connection.State == ConnectionState.Disconnected);
        });
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met in time.");
            await Task.Delay(10);
        }
    }

    /// <summary>Acknowledges every frame except the first, to exercise retransmission.</summary>
    private sealed class DropFirstWriteTransport : IByteTransport
    {
        private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
        private readonly FrameDecoder _decoder = new();
        public int Writes { get; private set; }

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct)
        {
            var data = await _incoming.Reader.ReadAsync(ct);
            data.CopyTo(buffer);
            return data.Length;
        }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
        {
            foreach (var frame in _decoder.Feed(data.Span))
                if (++Writes > 1) _incoming.Writer.TryWrite(FrameEncoder.EncodeAck((byte)(frame.Sequence ^ 1)));
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _incoming.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }
}
