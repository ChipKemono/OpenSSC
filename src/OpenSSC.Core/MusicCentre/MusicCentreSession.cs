using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Link;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.MusicCentre;

/// <summary>A battery reading from a Music Centre device.</summary>
public sealed record MusicCentreBattery(int Percent, bool IsCharging);

/// <summary>
/// A session with a device from the SongPal / Music Centre era. Two protocols are in use, Tandem and
/// MC1; both share the Sound Connect framing with their own frame types and message sets, and both
/// let the device describe its settings. Subclasses turn that into <see cref="Controls"/>, and the
/// app shows those without knowing which protocol is underneath.
/// <para>Events are raised on a background thread, one at a time.</para>
/// </summary>
public abstract class MusicCentreSession : IDeviceSession
{
    private readonly FrameLink _link;
    private readonly byte _frameType;
    private readonly List<Pending> _pending = [];
    private readonly object _gate = new();
    private readonly List<DeviceControl> _controls = [];
    private readonly Dictionary<string, ControlState> _states = [];
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected MusicCentreSession(IByteTransport transport, byte frameType, string tag, SessionOptions? options)
    {
        Tag = tag;
        Options = options ?? new SessionOptions();
        _frameType = frameType;
        _link = new FrameLink(transport, tag, Options.AckTimeout, Options.Time) { NeverDuplicate = IsRestartFrame };
        _link.FrameReceived += OnFrame;
        _link.Closed += () =>
        {
            _closed.TrySetResult();
            Closed?.Invoke();
        };
    }

    public string Tag { get; }
    public SessionState State { get => IsOpen ? field : SessionState.NoLink; private set; } = SessionState.NoLink;
    public DeviceIdentity Identity { get; protected set; } = DeviceIdentity.Empty;
    public MusicCentreBattery? Battery { get; private set; }
    public bool IsOpen => _link.IsOpen;
    protected SessionOptions Options { get; }

    /// <summary>The protocol and its version, for the device information card.</summary>
    public abstract string ProtocolDescription { get; }

    /// <summary>Every control the device described, in its own order.</summary>
    public IReadOnlyList<DeviceControl> Controls
    {
        get { lock (_gate) return _controls.ToArray(); }
    }

    public event Action? Closed;

    /// <summary>A control's state arrived or changed.</summary>
    public event Action<DeviceControl, ControlState>? ControlChanged;

    public event Action<MusicCentreBattery>? BatteryChanged;

    /// <summary>The device started over and described itself again; <see cref="Controls"/> has been replaced.</summary>
    public event Action? Restarted;

    /// <summary>The last state reported for a control, or null if the device hasn't reported one.</summary>
    public ControlState? StateOf(string key)
    {
        lock (_gate) return _states.GetValueOrDefault(key);
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        State = SessionState.BearerOpen;
        _link.Start();
        await HandshakeAsync(cancellationToken).ConfigureAwait(false);
        if (!IsOpen) throw SessionException.Closed(CloseReason);
        State = SessionState.Operational;
        Log.Info($"[{Tag}] {ProtocolDescription}; model \"{Identity.ModelName}\", firmware \"{Identity.FirmwareVersion}\", {Controls.Count} controls: " +
                 string.Join(", ", Controls.Select(c => $"{c.Group}/{c.Title} ({c.Kind})")));
    }

    /// <summary>Runs the protocol's handshake, filling in the identity and the controls.</summary>
    protected abstract Task HandshakeAsync(CancellationToken cancellationToken);

    /// <summary>Asks for the current value of every control. Answers arrive as <see cref="ControlChanged"/>.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        foreach (var control in Controls)
        {
            if (cancellationToken.IsCancellationRequested || !IsOpen) return;
            if (QueryFor(control.Key) is { } query) await SendAsync(query, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The message that asks for a control's value, or null if it has none to ask for.</summary>
    protected abstract byte[]? QueryFor(string key);

    /// <summary>A 16-bit ID as the two bytes messages carry it in.</summary>
    protected static (byte High, byte Low) Split(int id) => ((byte)(id >> 8), (byte)id);

    /// <summary>Asks for the battery level, on devices that have one.</summary>
    public abstract Task RefreshBatteryAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Changes a setting, then reads it back, so <see cref="StateOf"/> is up to date when this completes.
    /// Returns false if the device didn't acknowledge the change.
    /// </summary>
    public abstract Task<bool> WriteAsync(DeviceControl control, ControlWrite write, CancellationToken cancellationToken = default);

    /// <summary>Handles one message from the device.</summary>
    protected abstract void OnMessage(byte[] payload);

    /// <summary>
    /// True for messages that must be delivered even when they repeat the previous one byte for byte,
    /// because the device sends them to start over.
    /// </summary>
    protected virtual bool IsRestart(byte[] payload) => false;

    private bool IsRestartFrame(Frame frame) =>
        FrameType.PayloadTable(frame.Type) == _frameType && IsRestart(frame.Payload);

    // ------------------------------------------------------------------ state, for subclasses

    /// <summary>Replaces every control and forgets their states.</summary>
    protected void SetControls(IEnumerable<DeviceControl> controls)
    {
        lock (_gate)
        {
            _controls.Clear();
            _controls.AddRange(controls);
            _states.Clear();
        }
    }

    /// <summary>Replaces one control's description, keeping its state.</summary>
    protected void ReplaceControl(DeviceControl control)
    {
        lock (_gate)
        {
            int index = _controls.FindIndex(c => c.Key == control.Key);
            if (index >= 0) _controls[index] = control;
        }
    }

    protected DeviceControl? FindControl(string key)
    {
        lock (_gate) return _controls.Find(c => c.Key == key);
    }

    /// <summary>Updates a control's state and tells listeners. Ignores controls the device didn't describe.</summary>
    protected void UpdateState(string key, Func<ControlState, ControlState> change)
    {
        DeviceControl? control;
        ControlState state;
        lock (_gate)
        {
            control = _controls.Find(c => c.Key == key);
            if (control is null) return;
            state = change(_states.GetValueOrDefault(key) ?? new ControlState());
            _states[key] = state;
        }
        ControlChanged?.Invoke(control, state);
    }

    protected void UpdateBattery(MusicCentreBattery battery)
    {
        Battery = battery;
        BatteryChanged?.Invoke(battery);
    }

    protected void RaiseRestarted() => Restarted?.Invoke();

    // ------------------------------------------------------------------ messages

    protected Task<bool> SendAsync(byte[] payload, CancellationToken cancellationToken) =>
        _link.SendAsync(_frameType, payload, cancellationToken);

    /// <summary>Sends a message and waits for the first one that <paramref name="isReply"/> accepts. Null on time-out.</summary>
    protected async Task<byte[]?> RequestAsync(byte[] payload, Func<byte[], bool> isReply, CancellationToken cancellationToken,
        TimeSpan? timeout = null)
    {
        var pending = new Pending(isReply);
        lock (_pending) _pending.Add(pending);
        try
        {
            if (!await SendAsync(payload, cancellationToken).ConfigureAwait(false)) return null;
            return await WaitAsync(pending.Reply.Task, timeout ?? Options.ReplyTimeout, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_pending) _pending.Remove(pending);
        }
    }

    /// <summary>The task's result, or null if it takes longer than <paramref name="timeout"/> or the channel closes.</summary>
    protected async Task<T?> WaitAsync<T>(Task<T> task, TimeSpan timeout, CancellationToken cancellationToken) where T : class
    {
        try
        {
            var finished = await Task.WhenAny(task, _closed.Task).WaitAsync(timeout, Options.Time, cancellationToken).ConfigureAwait(false);
            return finished == task ? await task.ConfigureAwait(false) : null;
        }
        catch (TimeoutException) { return null; }
    }

    /// <summary>
    /// Reads a reply, or returns <paramref name="otherwise"/> if there is none or it is too short for
    /// what it should hold. One bad reply then costs one piece of information, not the connection.
    /// </summary>
    protected T Read<T>(byte[]? reply, Func<byte[], T> read, T otherwise)
    {
        if (reply is null) return otherwise;
        try { return read(reply); }
        catch (Exception ex) when (IsTooShort(ex))
        {
            LogTooShort(reply);
            return otherwise;
        }
    }

    /// <summary>What reading past the end of a message throws: from an index, a span or a <see cref="PayloadCursor"/>.</summary>
    private static bool IsTooShort(Exception ex) => ex is IndexOutOfRangeException or ArgumentOutOfRangeException or MalformedMessageException;

    private void LogTooShort(byte[] payload) => Log.Warn($"[{Tag}] message too short: {LogText.Brief(payload)}");

    private void OnFrame(Frame frame)
    {
        if (FrameType.PayloadTable(frame.Type) != _frameType)
        {
            Log.Trace($"[{Tag}] ignoring frame type 0x{frame.Type:X2}");
            return;
        }

        if (frame.Payload.Length == 0) return;

        // Update our own state first, so whoever is waiting for the reply sees it applied.
        try { OnMessage(frame.Payload); }
        catch (Exception ex) when (IsTooShort(ex)) { LogTooShort(frame.Payload); }

        Pending[] waiting;
        lock (_pending) waiting = _pending.ToArray();
        foreach (var pending in waiting)
            if (pending.IsReply(frame.Payload)) pending.Reply.TrySetResult(frame.Payload);
    }

    public string? CloseReason
    {
        get => field ?? (_link.HasStoppedAnswering ? SessionException.StoppedAnswering : null);
        protected set;
    }

    public Task CloseAsync() => _link.CloseAsync();

    public async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    private sealed class Pending(Func<byte[], bool> isReply)
    {
        public Func<byte[], bool> IsReply { get; } = isReply;
        public TaskCompletionSource<byte[]> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
