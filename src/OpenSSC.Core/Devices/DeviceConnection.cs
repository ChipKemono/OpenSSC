using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Messages;
using OpenSSC.Core.MusicCentre.Mc1;
using OpenSSC.Core.MusicCentre.Tandem;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Devices;

public enum ConnectionState
{
    /// <summary>The device is not connected to this PC over Bluetooth.</summary>
    Disconnected,
    /// <summary>Opening the control channel or running the session handshake.</summary>
    Connecting,
    /// <summary>The session is operational.</summary>
    Connected,
    /// <summary>The device is connected for audio, but its control channel is unavailable. Retrying.</summary>
    Failed,
}

/// <summary>Timing for <see cref="DeviceConnection"/>. Tests shorten these.</summary>
public sealed record DeviceConnectionOptions
{
    /// <summary>
    /// Delay before each attempt to open the control channel. The service may not accept a
    /// connection the instant the Bluetooth link comes up, and some devices refuse connections
    /// made in quick succession (spec §6.1).
    /// </summary>
    public TimeSpan[] OpenAttemptDelays { get; init; } =
        [TimeSpan.FromMilliseconds(800), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)];

    /// <summary>Back-off between reconnection rounds while the Bluetooth link stays up.</summary>
    public TimeSpan[] ReconnectDelays { get; init; } =
        [TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    /// <summary>
    /// How long a session has to last for the back-off to start afresh. When another app keeps taking
    /// the channel, sessions are short, and OpenSSC should give way rather than take it back each time.
    /// </summary>
    public TimeSpan StableAfter { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan OpenTimeout { get; init; } = TimeSpan.FromSeconds(20);

    public SessionOptions Session { get; init; } = new();
}

/// <summary>
/// Keeps a control session open while a device's Bluetooth link is up. It opens the control
/// channel when the device connects, retries with back-off when the channel cannot be opened or
/// the device closes it (typically because the official app on a phone took it over), and closes
/// it when the device disconnects.
/// <para>
/// Single-threaded by design: create and use it on one thread (the UI thread in the app).
/// Callbacks from the transport and the endpoint are posted to the <see cref="SynchronizationContext"/>
/// captured at construction, so all events are raised on that thread.
/// </para>
/// </summary>
public sealed class DeviceConnection : IAsyncDisposable
{
    private readonly SynchronizationContext _context;
    private readonly DeviceConnectionOptions _options;
    private readonly TimeProvider _time;
    private CancellationTokenSource? _attemptCts;
    private CancellationTokenSource? _reconnectCts;
    private int _generation;
    private int _reconnectAttempt;
    private long _connectedAt;
    private bool _disposed;

    public DeviceConnection(IDeviceEndpoint endpoint, DeviceConnectionOptions? options = null)
    {
        Endpoint = endpoint;
        _options = options ?? new DeviceConnectionOptions();
        _time = _options.Session.Time;
        _context = SynchronizationContext.Current ?? new SynchronizationContext();
        endpoint.ConnectionChanged += OnEndpointConnectionChanged;
        endpoint.ChannelOffered += OnChannelOffered;
    }

    public IDeviceEndpoint Endpoint { get; }
    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public IDeviceSession? Session { get; private set; }
    public OpenedTransport? Transport { get; private set; }
    public string? ErrorMessage { get; private set; }

    /// <summary>Raised with the previous and the new state.</summary>
    public event Action<ConnectionState, ConnectionState>? StateChanged;

    /// <summary>Raised when the control channel opens, before the session is set up.</summary>
    public event Action<OpenedTransport>? ChannelOpened;

    /// <summary>Raised when a session becomes operational; features are built from it.</summary>
    public event Action<IDeviceSession>? SessionReady;

    /// <summary>Every Sound Connect message from the current session's device.</summary>
    public event Action<ProtocolMessage>? MessageReceived;

    /// <summary>Connects now if the device is already connected over Bluetooth.</summary>
    public void Start()
    {
        if (Endpoint.IsConnected) ConnectInBackground();
    }

    private async void ConnectInBackground()
    {
        try { await ConnectAsync(); }
        catch (Exception ex)
        {
            // Not expected. Without this the page would stay at "Connecting" for good.
            Log.Error($"[{Endpoint.Name}] connecting failed", ex);
            if (State == ConnectionState.Connecting) Fail("Something went wrong in OpenSSC while connecting. The log has the details.");
        }
    }

    public async Task ConnectAsync()
    {
        if (_disposed || State is ConnectionState.Connecting or ConnectionState.Connected) return;
        int generation = ++_generation;
        CancelReconnect();
        ErrorMessage = null;
        SetState(ConnectionState.Connecting);

        CancelAttempt();
        _attemptCts = new CancellationTokenSource();
        var ct = _attemptCts.Token;

        OpenedTransport? opened = null;
        Exception? lastError = null;
        foreach (var delay in _options.OpenAttemptDelays)
        {
            if (generation != _generation) return;
            if (!Endpoint.IsConnected)
            {
                SetState(ConnectionState.Disconnected);
                return;
            }
            try
            {
                await Task.Delay(delay, _time, ct);
                using var timer = new CancellationTokenSource(_options.OpenTimeout, _time);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);
                opened = await Endpoint.OpenControlTransportAsync(timeout.Token);
                break;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
                Log.Warn($"[{Endpoint.Name}] control channel attempt failed: {ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}"
                    + (ex.InnerException is { } cause ? $" ({cause.GetType().Name} 0x{cause.HResult:X8}: {cause.Message})" : ""));
            }
        }

        if (generation != _generation)
        {
            if (opened is not null) await opened.Transport.DisposeAsync();
            return;
        }
        if (opened is null)
        {
            Fail(DescribeForUser(lastError), retry: lastError is not ControlServiceNotFoundException);
            return;
        }

        var session = CreateSession(opened);
        session.Closed += () => Post(() => OnSessionClosed(session));
        Session = session;
        Transport = opened;
        ChannelOpened?.Invoke(opened);

        try
        {
            await session.InitializeAsync(ct);
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(Session, session) || generation != _generation) return;
            Log.Warn($"[{Endpoint.Name}] session set-up failed: {ex.Message}");
            Session = null;
            await session.CloseAsync();
            Fail(ex is SessionException ? ex.Message : "The device didn't respond to OpenSSC.");
            return;
        }

        if (!ReferenceEquals(Session, session) || generation != _generation) return;
        _connectedAt = _time.GetTimestamp();
        SetState(ConnectionState.Connected);
        SessionReady?.Invoke(session);
    }

    private IDeviceSession CreateSession(OpenedTransport opened)
    {
        switch (opened.Protocol)
        {
            case ControlProtocol.MusicCentreTandem:
                return new TandemSession(opened.Transport, Endpoint.Name, _options.Session);
            case ControlProtocol.MusicCentreMc1:
                return new Mc1Session(opened.Transport, Endpoint.Name, _options.Session);
            default:
                var session = new DeviceSession(opened.Transport, opened.Generation, Endpoint.Name, _options.Session);
                session.MessageReceived += message => Post(() =>
                {
                    if (ReferenceEquals(Session, session)) MessageReceived?.Invoke(message);
                });
                return session;
        }
    }

    /// <summary>Closes the control channel. Does not touch the Bluetooth audio connection.</summary>
    public async Task DisconnectAsync()
    {
        _generation++;
        CancelReconnect();
        CancelAttempt();
        _reconnectAttempt = 0;
        var session = Session;
        Session = null;
        // Before waiting for the channel to close, so a device that comes back meanwhile isn't missed.
        SetState(ConnectionState.Disconnected);
        if (session is not null) await session.CloseAsync();
    }

    /// <summary>User-initiated retry: resets the back-off.</summary>
    public Task RetryNowAsync()
    {
        _reconnectAttempt = 0;
        if (State == ConnectionState.Failed) SetState(ConnectionState.Disconnected);
        return ConnectAsync();
    }

    private void OnSessionClosed(IDeviceSession session)
    {
        if (!ReferenceEquals(Session, session)) return;
        Session = null;
        if (State is not (ConnectionState.Connected or ConnectionState.Connecting)) return;
        CancelAttempt(); // the set-up may still be waiting for a reply
        if (State == ConnectionState.Connected && _time.GetElapsedTime(_connectedAt) >= _options.StableAfter) _reconnectAttempt = 0;

        if (Endpoint.IsConnected)
        {
            ErrorMessage = session.CloseReason ?? "The device closed the settings connection. This usually means another app, such as Sony Sound Connect or Music Center on a phone, is using it. OpenSSC keeps trying.";
            SetState(ConnectionState.Failed);
            ScheduleReconnect();
        }
        else
        {
            SetState(ConnectionState.Disconnected);
        }
    }

    private void Fail(string message, bool retry = true)
    {
        ErrorMessage = $"{message} {(retry ? "OpenSSC keeps trying." : "OpenSSC tries again when the device reconnects.")}";
        SetState(ConnectionState.Failed);
        if (retry) ScheduleReconnect();
    }

    /// <summary>What to tell the user about a channel that didn't open. The details are in the log.</summary>
    private static string DescribeForUser(Exception? error) => error switch
    {
        ControlChannelException => error.Message,
        OperationCanceledException => "The device took too long to answer.",
        _ => "The settings connection couldn't be opened. Another app, such as Sony Sound Connect or Music Center on a phone, may be using it.",
    };

    private void ScheduleReconnect()
    {
        CancelReconnect();
        if (_disposed || !Endpoint.IsConnected) return;
        var delays = _options.ReconnectDelays;
        var delay = delays[Math.Min(_reconnectAttempt, delays.Length - 1)];
        _reconnectAttempt++;
        Log.Info($"[{Endpoint.Name}] reconnecting in {delay.TotalSeconds:0}s");
        _reconnectCts = new CancellationTokenSource();
        ReconnectLater(delay, _reconnectCts.Token);
    }

    private async void ReconnectLater(TimeSpan delay, CancellationToken ct)
    {
        try { await Task.Delay(delay, _time, ct); }
        catch (OperationCanceledException) { return; }
        if (State == ConnectionState.Failed && Endpoint.IsConnected) ConnectInBackground();
    }

    private void CancelReconnect()
    {
        _reconnectCts?.Cancel();
        _reconnectCts?.Dispose();
        _reconnectCts = null;
    }

    private void CancelAttempt()
    {
        _attemptCts?.Cancel();
        _attemptCts?.Dispose();
        _attemptCts = null;
    }

    private void OnChannelOffered(object? sender, EventArgs e) => Post(() =>
    {
        // While connecting, the endpoint picks the channel up by itself.
        if (!_disposed && Endpoint.IsConnected && (State is ConnectionState.Disconnected or ConnectionState.Failed)) ConnectInBackground();
    });

    private void OnEndpointConnectionChanged(object? sender, EventArgs e) => Post(() =>
    {
        if (_disposed) return;
        Log.Info($"[{Endpoint.Name}] Bluetooth {(Endpoint.IsConnected ? "connected" : "disconnected")}");
        if (Endpoint.IsConnected)
        {
            if (State is ConnectionState.Disconnected or ConnectionState.Failed) ConnectInBackground();
        }
        else
        {
            DisconnectAsync().LogFailure($"[{Endpoint.Name}] closing the channel");
        }
    });

    private void SetState(ConnectionState state)
    {
        if (State == state) return;
        var previous = State;
        State = state;
        StateChanged?.Invoke(previous, state);
    }

    private void Post(Action action) => _context.Post(_ => action(), null);

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        Endpoint.ConnectionChanged -= OnEndpointConnectionChanged;
        Endpoint.ChannelOffered -= OnChannelOffered;
        await DisconnectAsync();
    }
}
