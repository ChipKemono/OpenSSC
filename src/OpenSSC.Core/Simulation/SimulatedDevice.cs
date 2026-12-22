using System.Text;
using System.Threading.Channels;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.Simulation;

/// <summary>
/// A scripted Sony device that speaks the framed control protocol, for unit tests and the app's
/// demo mode. It answers queries from a reply table and models settings generically: a status,
/// parameter or extended set stores the new value and sends the matching notification, which is
/// how real devices behave (spec §6.4). Profiles add custom handlers for anything smarter.
/// </summary>
public sealed class SimulatedDevice
{
    private readonly Dictionary<(ControlTable Table, byte Id, byte Sub), byte[]> _replies = new();
    private readonly List<Func<SimulatedDevice, ProtocolMessage, bool>> _handlers = [];
    private readonly object _gate = new();
    private SimulatedTransport? _active;

    public SimulatedDevice(ProtocolGeneration generation)
    {
        Generation = generation;
    }

    public ProtocolGeneration Generation { get; }

    /// <summary>Every message the host has sent, oldest first. Useful in tests.</summary>
    public List<ProtocolMessage> Received { get; } = [];

    /// <summary>
    /// The protocol the device speaks. Music Centre devices set <see cref="FrameHandler"/>, as the reply
    /// table and handlers here only understand Sound Connect messages.
    /// </summary>
    public ControlProtocol Protocol { get; init; } = ControlProtocol.SoundConnect;

    /// <summary>Handles data frames that aren't Sound Connect messages.</summary>
    public Action<Frame>? FrameHandler { get; set; }

    /// <summary>Runs when a host opens the channel, for devices that speak first.</summary>
    public Action? Opened { get; set; }

    /// <summary>Every frame passed to <see cref="FrameHandler"/>, oldest first.</summary>
    public List<Frame> ReceivedFrames { get; } = [];

    /// <summary>When true, the device never answers (to test time-outs).</summary>
    public bool Silent { get; set; }

    // ------------------------------------------------------------------ scripting

    /// <summary>Answers <c>[id, sub, …]</c> with <paramref name="reply"/>.</summary>
    public SimulatedDevice Reply(ControlTable table, byte id, byte sub, params byte[] reply)
    {
        lock (_gate) _replies[(table, id, sub)] = reply;
        return this;
    }

    public SimulatedDevice Capability(SettingAddress a, params byte[] fields) => Store(a, Operation.CapabilityQuery, fields);
    public SimulatedDevice Status(SettingAddress a, params byte[] fields) => Store(a, Operation.StatusQuery, fields);
    public SimulatedDevice Parameter(SettingAddress a, params byte[] fields) => Store(a, Operation.ParameterQuery, fields);
    public SimulatedDevice Extended(SettingAddress a, params byte[] fields) => Store(a, Operation.ExtendedQuery, fields);

    private SimulatedDevice Store(SettingAddress a, Operation query, byte[] fields) =>
        Reply(a.Table, a.IdOf(query), a.SubFunction, [(byte)(a.IdOf(query) + 1), a.SubFunction, .. fields]);

    /// <summary>The stored reply for a query, for custom handlers that derive one value from another.</summary>
    public byte[]? StoredReply(ControlTable table, byte queryId, byte sub)
    {
        lock (_gate) return _replies.TryGetValue((table, queryId, sub), out var r) ? (byte[])r.Clone() : null;
    }

    /// <summary>Adds a handler that runs before the generic behaviour. Return true when handled.</summary>
    public SimulatedDevice On(Func<SimulatedDevice, ProtocolMessage, bool> handler)
    {
        _handlers.Add(handler);
        return this;
    }

    public SimulatedDevice ProtocolInfo() => Generation == ProtocolGeneration.Gen2
        ? Reply(ControlTable.Table1, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x21, 0x00, 0x00)
        : Reply(ControlTable.Table1, 0x00, 0x00, 0x01, 0x00, 0x02, 0x00);

    public SimulatedDevice DeviceText(byte sub, string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        return Reply(ControlTable.Table1, 0x04, sub, [0x05, sub, (byte)bytes.Length, .. bytes]);
    }

    /// <summary>Capability list: (id, 0x00) pairs on generation 2, single IDs on generation 1.</summary>
    public SimulatedDevice Capabilities(ControlTable table, params byte[] ids)
    {
        var entries = Generation == ProtocolGeneration.Gen2 ? ids.SelectMany(id => new byte[] { id, 0x00 }) : ids;
        return Reply(table, 0x06, 0x00, [0x07, 0x00, (byte)ids.Length, .. entries]);
    }

    // ------------------------------------------------------------------ runtime

    /// <summary>Opens a host-side transport. A new connection replaces the previous one.</summary>
    public IByteTransport Connect()
    {
        lock (_gate)
        {
            _active?.CloseFromDevice();
            _active = new SimulatedTransport(this);
            if (!Silent) Opened?.Invoke();
            return _active;
        }
    }

    /// <summary>Sends a frame of any type.</summary>
    public void SendFrame(byte frameType, byte[] payload) => _active?.SendToHost(frameType, payload);

    internal void Handle(Frame frame)
    {
        lock (ReceivedFrames) ReceivedFrames.Add(frame);
        if (!Silent) FrameHandler?.Invoke(frame);
    }

    /// <summary>Sends an unsolicited message, as a device button press would.</summary>
    public void Notify(ControlTable table, params byte[] payload) => _active?.SendToHost((byte)table, payload);

    /// <summary>Drops the control channel, as a device does when another app takes it.</summary>
    public void CloseChannel() => _active?.CloseFromDevice();

    internal void Handle(SimulatedTransport transport, ProtocolMessage message)
    {
        lock (Received) Received.Add(message);
        if (Silent) return;

        foreach (var handler in _handlers)
            if (handler(this, message)) return;

        var p = message.Payload;
        if (p.Length < 2) return;
        byte id = p[0], sub = p[1];

        byte[]? reply;
        lock (_gate) _replies.TryGetValue((message.Table, id, sub), out reply);
        if (reply is not null)
        {
            transport.SendToHost((byte)message.Table, reply);
            return;
        }

        // Generic set: status +4, parameter +8, extended +C. Store the new value under the matching
        // query and notify. Fields the set does not carry keep their stored values.
        int op = id & 0x0F;
        if (id >= 0x10 && op is 0x4 or 0x8 or 0xC)
        {
            byte queryId = (byte)(id - 2);
            byte[]? stored;
            lock (_gate) _replies.TryGetValue((message.Table, queryId, sub), out stored);
            if (stored is null) return;
            var updated = (byte[])stored.Clone();
            for (int i = 2; i < p.Length && i < updated.Length; i++) updated[i] = p[i];
            if (p.Length > updated.Length) updated = [updated[0], .. p.Skip(1)];
            lock (_gate) _replies[(message.Table, queryId, sub)] = updated;
            transport.SendToHost((byte)message.Table, [(byte)(id + 1), .. updated.Skip(1)]);
        }
    }

    internal void Detach(SimulatedTransport transport)
    {
        lock (_gate)
            if (ReferenceEquals(_active, transport)) _active = null;
    }

    /// <summary>Host-side end of the simulated control channel.</summary>
    internal sealed class SimulatedTransport : IByteTransport
    {
        private readonly SimulatedDevice _device;
        private readonly Channel<byte[]> _toHost = Channel.CreateUnbounded<byte[]>();
        private readonly FrameDecoder _decoder = new();
        private readonly object _sendGate = new();
        private byte[] _pending = [];
        private byte _sequence;
        private bool _closed;

        public SimulatedTransport(SimulatedDevice device) => _device = device;

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            if (_pending.Length == 0)
            {
                try
                {
                    _pending = await _toHost.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (ChannelClosedException)
                {
                    return 0;
                }
            }
            int n = Math.Min(buffer.Length, _pending.Length);
            _pending.AsSpan(0, n).CopyTo(buffer.Span);
            _pending = _pending[n..];
            return n;
        }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            if (_closed) throw new IOException("The simulated device closed the channel.");
            foreach (var frame in _decoder.Feed(data.Span))
            {
                if (frame.Type == FrameType.Ack) continue;
                if (FrameType.NeedsAck(frame.Type))
                    _toHost.Writer.TryWrite(FrameEncoder.EncodeAck((byte)(frame.Sequence ^ 1)));
                if (ProtocolMessage.FromFrame(frame) is { } message)
                {
                    try { _device.Handle(this, message); }
                    catch (Exception ex) { Log.Error("Simulated device handler failed", ex); }
                }
                else
                {
                    try { _device.Handle(frame); }
                    catch (Exception ex) { Log.Error("Simulated device handler failed", ex); }
                }
            }
            return ValueTask.CompletedTask;
        }

        public void SendToHost(byte frameType, byte[] payload)
        {
            lock (_sendGate)
            {
                if (_closed) return;
                _toHost.Writer.TryWrite(FrameEncoder.Encode(frameType, _sequence, payload));
                _sequence ^= 1;
            }
        }

        public void CloseFromDevice()
        {
            _closed = true;
            _toHost.Writer.TryComplete();
            _device.Detach(this);
        }

        public ValueTask DisposeAsync()
        {
            CloseFromDevice();
            return ValueTask.CompletedTask;
        }
    }
}
