using System.Collections.Concurrent;
using OpenSSC.Core.Framing;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Mc1;
using OpenSSC.Core.MusicCentre.Tandem;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// A session on a <see cref="ManualClock"/>, talking to a device that answers from a table. The
/// time-outs are the ones the app uses, so tests let exactly those pass.
/// </summary>
internal sealed class Rig<TSession> : IAsyncDisposable where TSession : MusicCentreSession
{
    /// <summary>A message neither protocol has, to find out how far the session has read.</summary>
    private const string Marker = "FE";

    /// <summary>How long, in real time, anything may take. The clock doesn't move by itself, so only a failing test gets there.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly byte _frameType;
    private readonly ConcurrentDictionary<string, Action> _answers = [];
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<TimeSpan> _waits = [];
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string _lastAsk = "";
    private int _delivered, _settled, _taken;

    public Rig(byte frameType, Func<IByteTransport, SessionOptions, TSession> open, Func<IByteTransport, IByteTransport>? link = null)
    {
        _frameType = frameType;
        Device.Script = (_, frame) => OnHostMessage(Convert.ToHexString(frame.Payload));
        // MC1 waits a moment before its first message. One test covers that; the others start at once.
        var options = new SessionOptions { Time = new NotingClock(Clock, NoteWait), SettleDelay = TimeSpan.Zero };
        var transport = new NotingTransport(Device, NoteChange);
        Session = open(link?.Invoke(transport) ?? transport, options);
        Session.Closed += () => _closed.TrySetResult();
    }

    public ManualClock Clock { get; } = new();
    public ScriptedTransport Device { get; } = new();
    public TSession Session { get; }

    /// <summary>Everything the host has sent.</summary>
    public IReadOnlyList<string> Sent => Device.Payloads;

    /// <summary>What the host has sent since the last call.</summary>
    public string[] TakeSent()
    {
        var all = Sent;
        var recent = all.Skip(_taken).ToArray();
        _taken = all.Count;
        return recent;
    }

    private void OnHostMessage(string message)
    {
        lock (_waits)
        {
            _lastAsk = message;
            _waits.Clear();
        }
        _answers.GetValueOrDefault(message)?.Invoke();
    }

    private void NoteWait(TimeSpan due)
    {
        lock (_waits) _waits.Add(due);
        NoteChange();
    }

    /// <summary>The host wrote something or began to wait.</summary>
    private void NoteChange() =>
        Interlocked.Exchange(ref _changed, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();

    /// <summary>Waits for something that comes true when the host writes, begins to wait, or finishes <paramref name="work"/>.</summary>
    private async Task UntilAsync(Func<bool> condition, string what, Task? work = null)
    {
        while (true)
        {
            Task changed = Volatile.Read(ref _changed).Task;
            if (condition()) return;
            try { await Task.WhenAny(changed, work ?? changed).WaitAsync(Patience, Ct); }
            catch (TimeoutException) { throw new TimeoutException($"The session never got to {what}. It sent: {string.Join(" ", Sent)}"); }
        }
    }

    // ------------------------------------------------------------------ the device's side

    /// <summary>What the device sends back when the host sends <paramref name="ask"/>. Replaces the earlier answer.</summary>
    public Rig<TSession> On(string ask, params string[] answers) => On(ask, () => { foreach (string answer in answers) Send(answer); });

    public Rig<TSession> On(string ask, Action act)
    {
        _answers[Wire.Hex(ask)] = act;
        return this;
    }

    public void Send(string message) => Send(Wire.Bytes(message));

    public void Send(byte[] payload)
    {
        Interlocked.Increment(ref _delivered);
        Device.Send(_frameType, payload);
    }

    // ------------------------------------------------------------------ the host's side

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Task InitializeAsync() => Session.InitializeAsync(Ct).WaitAsync(Patience, Ct);

    /// <summary>Waits until the session has noticed that its channel is gone.</summary>
    public Task ClosedAsync() => _closed.Task.WaitAsync(Patience, Ct);

    /// <summary>Waits until the session has handled everything the device sent.</summary>
    public async Task SettleAsync()
    {
        // The session acknowledges a message before it handles it, and handles them one at a time.
        Send(Marker);
        int delivered = Volatile.Read(ref _delivered);
        await UntilAsync(() => Device.Acknowledgements.Count >= delivered, "reading every message");
        _settled = delivered;
    }

    public async Task ReceiveAsync(string message)
    {
        Send(message);
        await SettleAsync();
    }

    /// <summary>Waits until the host has sent a message, for the ones the session sends by itself.</summary>
    public Task AskedAsync(string message, int times = 1) =>
        UntilAsync(() => Sent.Skip(_taken).Count(p => p == message) >= times, $"sending {message}");

    /// <summary>Reads every value, as the app does after connecting.</summary>
    public async Task RefreshAsync()
    {
        await Session.RefreshAsync(Ct).WaitAsync(Patience, Ct);
        await Session.RefreshBatteryAsync(Ct).WaitAsync(Patience, Ct);
        await SettleAsync();
    }

    public DeviceControl Control(string title) => Session.Controls.Single(c => c.Title == title);

    public ControlState State(string title) => Session.StateOf(Control(title).Key) ?? throw new InvalidOperationException($"\"{title}\" has no state yet.");

    /// <summary>"Group / title" of every control.</summary>
    public string[] Listing => Session.Controls.Select(c => $"{c.Group} / {c.Title}").ToArray();

    public Task<bool> WriteAsync(string title, double value) => WriteAsync(title, new ControlWrite { Value = value });

    public Task<bool> WriteAsync(string title, ControlWrite write) =>
        Session.WriteAsync(Control(title), write, Ct).WaitAsync(Patience, Ct);

    /// <summary>
    /// Waits until the session, having sent <paramref name="ask"/> and nothing since, is waiting this
    /// long for something. An empty <paramref name="ask"/> means before its first message.
    /// </summary>
    public Task WaitingAsync(string ask, double seconds) =>
        UntilAsync(() => IsWaiting(ask, seconds), $"waiting {seconds} s after \"{ask}\"");

    /// <summary>
    /// Waits as <see cref="WaitingAsync"/> does, then lets that time pass. What the device has sent by
    /// then is read first, as it would be in all that time.
    /// </summary>
    public async Task LapseAsync(string ask, double seconds)
    {
        await WaitingAsync(ask, seconds);
        if (Volatile.Read(ref _delivered) != _settled) await SettleAsync();
        Clock.Advance(TimeSpan.FromSeconds(seconds));
    }

    /// <summary>
    /// Lets that time pass for a session that may also notice without waiting that there is nothing to wait for.
    /// Either is fine, as long as the work ends.
    /// </summary>
    public async Task LapseUnlessDoneAsync(Task work, double seconds)
    {
        await UntilAsync(() => work.IsCompleted || IsWaiting(null, seconds), $"its end, or waiting {seconds} s", work);
        if (!work.IsCompleted) Clock.Advance(TimeSpan.FromSeconds(seconds));
    }

    /// <remarks>
    /// Looking at the clock's running timers isn't enough: a wait that has just been answered can
    /// still be there for a moment, and looks the same as the next one.
    /// </remarks>
    private bool IsWaiting(string? ask, double seconds)
    {
        lock (_waits) return (ask is null || ask == _lastAsk) && _waits.Contains(TimeSpan.FromSeconds(seconds));
    }

    public ValueTask DisposeAsync() => Session.DisposeAsync();

    /// <summary>The device's channel, saying when the host has written.</summary>
    private sealed class NotingTransport(IByteTransport inner, Action note) : IByteTransport
    {
        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

        public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            await inner.WriteAsync(data, cancellationToken).ConfigureAwait(false);
            note();
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    /// <summary>The rig's clock, saying what the session starts to wait for.</summary>
    private sealed class NotingClock(ManualClock clock, Action<TimeSpan> note) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => clock.LocalTimeZone;
        public override long TimestampFrequency => clock.TimestampFrequency;
        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
        public override long GetTimestamp() => clock.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = clock.CreateTimer(callback, state, dueTime, period);
            note(dueTime);
            return timer;
        }
    }
}

internal static class Rig
{
    /// <summary>TV, Bluetooth and two HDMI inputs, on version 5.010.</summary>
    public const string Introduction = "00 5010 40 04 1700 0B00 1800 1801";

    /// <summary>The same version without any source, so that only the settings under test are asked for.</summary>
    public const string NoSources = "00 5010 40 00";

    /// <summary>Bluetooth, USB and audio in, on version 4.000.</summary>
    public const string OlderIntroduction = "00 4000 10 03 0B 02 05";

    /// <summary>A Tandem device that introduces itself, and describes itself at the end of the host's part of the set-up.</summary>
    public static Rig<TandemSession> Tandem(string introduction, params string[] description)
    {
        var rig = QuietTandem(description);
        rig.Send(introduction);
        return rig;
    }

    /// <summary>A Tandem device that says nothing until it is asked.</summary>
    public static Rig<TandemSession> QuietTandem(string[] description, Func<IByteTransport, IByteTransport>? link = null)
    {
        var rig = new Rig<TandemSession>(FrameType.Generic, (transport, options) => new TandemSession(transport, "test", options), link);
        // The last message of the host's part: older versions have no 0F 02.
        rig.On("05000001", () => { if (!rig.Sent.Contains("0F01")) Describe(); });
        return rig.On("0F02", Describe);

        void Describe()
        {
            foreach (string message in description) rig.Send(message);
            rig.Send("03");
        }
    }

    /// <summary>A Tandem device after set-up, with only the settings it describes.</summary>
    public static Task<Rig<TandemSession>> ReadyTandemAsync(params string[] description) => Tandem(NoSources, description).ReadyAsync();

    /// <summary>
    /// An MC1 device with these functions. It wants the time and the language, and answers for its
    /// volume, two sources and battery; anything else needs an <see cref="Rig{T}.On(string, string[])"/>.
    /// </summary>
    public static Rig<Mc1Session> Mc1(string functions, Func<IByteTransport, IByteTransport>? link = null) =>
        new Rig<Mc1Session>(FrameType.SpeakerTable1, (transport, options) => new Mc1Session(transport, "test", options), link)
            .On("0000", "01 00 02000400")
            .On("0200", "03 00 01 'AABBCC' 02 00 01")
            .On("0400", "05 00 'SRS-MC1'")
            .On("0401", "05 01 '2.0.0'")
            .On("0403", "05 03 04")
            .On("0600", $"07 00 {Wire.Bytes(functions).Length:X2} {functions}")
            .On("0800134507", "09 00 00")
            .On("0800134509", "09 00 00") // the time after one question went unanswered
            .On("080101", "09 01 00")
            .On("D0D0", "D1 D0 00 32")
            .On("D6D0", "D7 D0 0C")
            .On("2020", "21 20 02 17 A0")
            .On("2620", "27 20 17")
            .On("C2C2", "C3 C2 50 00 00");

    /// <summary>Gives an MC1 device a settings tree. Every setting in it needs an answer to its status query.</summary>
    public static Rig<Mc1Session> WithTree(this Rig<Mc1Session> rig, string json) => rig.WithArchive(Wire.Zip(json));

    public static Rig<Mc1Session> WithArchive(this Rig<Mc1Session> rig, byte[] archive) =>
        rig.On("3030", () => rig.Send([0x31, 0x30, (byte)(archive.Length >> 8), (byte)archive.Length, .. archive]));

    /// <summary>Runs the set-up, and forgets what the host sent for it.</summary>
    public static async Task<Rig<T>> ReadyAsync<T>(this Rig<T> rig) where T : MusicCentreSession
    {
        await rig.InitializeAsync();
        rig.TakeSent();
        return rig;
    }
}
