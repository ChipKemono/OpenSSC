using System.Globalization;
using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Link;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Transport;
using static OpenSSC.Core.Messages.MessageGroups.Connection;

namespace OpenSSC.Core.Sessions;

/// <summary>
/// One protocol session over an open control channel (spec §6.1). <see cref="InitializeAsync"/>
/// walks the session from "bearer open" to "operational": protocol information, capability lists
/// and device identity. Afterwards features exchange messages through <see cref="IDeviceChannel"/>.
/// <para>Events are raised on a background thread.</para>
/// </summary>
public sealed class DeviceSession : IDeviceChannel, IDeviceSession
{
    private readonly FrameLink _link;
    private readonly SessionOptions _options;
    private readonly List<PendingRequest> _pending = [];

    public DeviceSession(IByteTransport transport, ProtocolGeneration? generationHint, string tag, SessionOptions? options = null)
    {
        Tag = tag;
        _options = options ?? new SessionOptions();
        Generation = generationHint ?? ProtocolGeneration.Gen2;
        _link = new FrameLink(transport, tag, _options.AckTimeout, _options.Time);
        _link.FrameReceived += OnFrame;
        _link.Closed += () => { State = SessionState.NoLink; Closed?.Invoke(); };
    }

    public string Tag { get; }
    public SessionState State { get; private set; } = SessionState.NoLink;
    public ProtocolGeneration Generation { get; private set; }
    public ProtocolInfo? ProtocolInfo { get; private set; }
    public CapabilitySet Capabilities { get; private set; } = CapabilitySet.Unknown;
    public DeviceIdentity Identity { get; private set; } = DeviceIdentity.Empty;
    public bool IsOpen => _link.IsOpen;

    /// <summary>Every control message from the device, including replies to handshake queries.</summary>
    public event Action<ProtocolMessage>? MessageReceived;

    public event Action? Closed;

    /// <summary>Runs the handshake. Throws <see cref="SessionException"/> if the device never answers.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        State = SessionState.BearerOpen;
        _link.Start();
        if (_options.SettleDelay > TimeSpan.Zero)
            await Task.Delay(_options.SettleDelay, _options.Time, cancellationToken).ConfigureAwait(false);

        // C → D: protocol information. Ask twice: the first frame after opening is sometimes ignored.
        ProtocolMessage? info = null;
        for (int attempt = 0; attempt < 2 && info is null && IsOpen; attempt++)
            info = await RequestAsync(ControlTable.Table1, [ProtocolInfoQuery, 0x00],
                m => m.Table == ControlTable.Table1 && m.Id == ProtocolInfoReply, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (info is null)
            throw new SessionException("The device did not answer the protocol query.");

        if (_link.IsSynchronised) State = SessionState.Synchronised;
        ProtocolInfo = ProtocolInfo.Decode(info.Payload);
        if (ProtocolInfo.Generation != Generation)
            Log.Info($"[{Tag}] protocol reply is {info.Length} bytes: generation {(int)ProtocolInfo.Generation} (channel suggested {(int)Generation})");
        Generation = ProtocolInfo.Generation;
        State = SessionState.ProtocolIdentified;
        Log.Info($"[{Tag}] protocol generation {(int)Generation}, revision {ProtocolInfo.Revision?.ToString("X8", CultureInfo.InvariantCulture) ?? "n/a"}, table 2 {(ProtocolInfo.Table2Available ? "available" : "unavailable")}");

        // D → E: capability lists. Table 2 has its own list on generation 2 only.
        var capabilities = new List<Capability>();
        bool known = false;
        var table1 = await RequestCapabilitiesAsync(ControlTable.Table1, cancellationToken).ConfigureAwait(false);
        if (table1 is not null)
        {
            capabilities.AddRange(table1);
            known = true;
        }
        if (Generation == ProtocolGeneration.Gen2 && ProtocolInfo.Table2Available)
        {
            var table2 = await RequestCapabilitiesAsync(ControlTable.Table2, cancellationToken).ConfigureAwait(false);
            if (table2 is not null) capabilities.AddRange(table2);
        }
        Capabilities = new CapabilitySet(capabilities, known);
        State = SessionState.CapabilitiesKnown;
        Log.Info(known
            ? $"[{Tag}] capabilities: {string.Join(" ", capabilities.Select(c => $"{(c.Table == ControlTable.Table1 ? "" : "T2:")}{c.Id:X2}"))}"
            : $"[{Tag}] no capability list; features will be probed");

        // E → F: identity. Feature state is read by the features themselves once they exist.
        string? model = await RequestTextAsync(0x01, cancellationToken).ConfigureAwait(false);
        string? firmware = await RequestTextAsync(0x02, cancellationToken).ConfigureAwait(false);
        var series = await RequestAsync(ControlTable.Table1, [DeviceInfoQuery, 0x03],
            m => m.Id == DeviceInfoReply && m.SubFunction == 0x03, TimeSpan.FromSeconds(1.5), cancellationToken).ConfigureAwait(false);
        Identity = new DeviceIdentity(model, firmware, series?.ByteAt(2), series?.ByteAt(3));
        Log.Info($"[{Tag}] model \"{model}\", firmware \"{firmware}\"");

        if (!IsOpen) throw new SessionException("The device closed the control channel during set-up.");
        State = SessionState.Operational;
    }

    private async Task<IReadOnlyList<Capability>?> RequestCapabilitiesAsync(ControlTable table, CancellationToken ct)
    {
        var reply = await RequestAsync(table, [CapabilityListQuery, 0x00],
            m => m.Table == table && m.Id == CapabilityListReply, cancellationToken: ct).ConfigureAwait(false);
        return reply is null ? null : CapabilityParser.Parse(reply, Generation);
    }

    private async Task<string?> RequestTextAsync(byte subFunction, CancellationToken ct)
    {
        var reply = await RequestAsync(ControlTable.Table1, [DeviceInfoQuery, subFunction],
            m => m.Id == DeviceInfoReply && m.SubFunction == subFunction, cancellationToken: ct).ConfigureAwait(false);
        return reply is null ? null : PayloadReader.ReadPrefixedString(reply.Payload, 2);
    }

    public Task<bool> SendAsync(ControlTable table, byte[] payload, CancellationToken cancellationToken = default) =>
        _link.SendAsync((byte)table, payload, cancellationToken);

    public async Task<ProtocolMessage?> RequestAsync(ControlTable table, byte[] payload, Func<ProtocolMessage, bool> isReply,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var request = new PendingRequest(isReply);
        lock (_pending) _pending.Add(request);
        try
        {
            if (!await SendAsync(table, payload, cancellationToken).ConfigureAwait(false)) return null;
            return await request.Reply.Task.WaitAsync(timeout ?? _options.ReplyTimeout, _options.Time, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            return null;
        }
        finally
        {
            lock (_pending) _pending.Remove(request);
        }
    }

    private void OnFrame(Framing.Frame frame)
    {
        if (ProtocolMessage.FromFrame(frame) is not { } message)
        {
            Log.Trace($"[{Tag}] ignoring frame type 0x{frame.Type:X2}");
            return;
        }

        PendingRequest[] waiting;
        lock (_pending) waiting = _pending.ToArray();
        foreach (var request in waiting)
            if (!request.Reply.Task.IsCompleted && request.IsReply(message))
                request.Reply.TrySetResult(message);

        MessageReceived?.Invoke(message);
    }

    public Task CloseAsync() => _link.CloseAsync();

    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);

    private sealed class PendingRequest(Func<ProtocolMessage, bool> isReply)
    {
        public Func<ProtocolMessage, bool> IsReply { get; } = isReply;
        public TaskCompletionSource<ProtocolMessage> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
