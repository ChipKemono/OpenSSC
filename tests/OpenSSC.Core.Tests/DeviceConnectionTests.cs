using OpenSSC.Core.Devices;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests;

/// <summary>Connecting, retrying, reconnecting and letting go, with the app's real delays on a manual clock.</summary>
public class DeviceConnectionTests
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300), Reply = TimeSpan.FromMilliseconds(2500);

    private readonly ManualClock _clock = new();
    private readonly ScriptedEndpoint _endpoint = new();
    private readonly List<ConnectionState> _states = [];

    private static TimeSpan Seconds(double value) => TimeSpan.FromSeconds(value);

    /// <summary>Runs a test on a stand-in for the UI thread, where the app creates its connections.</summary>
    private Task OnUiThread(Func<DeviceConnection, Task> body) => SingleThreadContext.RunAsync(async () =>
    {
        await using var connection = new DeviceConnection(_endpoint, new DeviceConnectionOptions { Session = new SessionOptions { Time = _clock } });
        connection.StateChanged += (_, state) => _states.Add(state);
        await body(connection);
    });

    /// <summary>A generation 1 device that answers the whole handshake.</summary>
    private static ScriptedTransport Healthy() => new()
    {
        Script = (device, frame) =>
        {
            string? reply = Convert.ToHexString(frame.Payload) switch
            {
                "0000" => "01000200",
                "0600" => "07000162",
                "0401" => "05010A57482D31303030584D34",
                "0402" => "050205322E332E31",
                "0403" => "05033001",
                _ => null,
            };
            if (reply is not null) device.Send(frame.Type, Convert.FromHexString(reply));
        },
    };

    private async Task ConnectedAsync(DeviceConnection connection)
    {
        await _clock.PassAsync(Seconds(0.8));
        await _clock.PassAsync(Settle);
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Connected, "connected");
    }

    [Fact]
    public Task Start_DoesNothingWhileBluetoothIsDisconnected() => OnUiThread(async connection =>
    {
        _endpoint.SetConnected(false);
        connection.Start();
        await Task.Yield();
        Assert.Equal((ConnectionState.Disconnected, 0), (connection.State, _endpoint.Opens));
        Assert.Empty(_clock.Armed);
    });

    [Fact]
    public Task RefusedChannel_IsTriedFourTimesThenReported() => OnUiThread(async connection =>
    {
        connection.Start();
        foreach (double delay in new[] { 0.8, 2, 2, 2 }) await _clock.PassAsync(Seconds(delay));
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Failed, "failed");

        Assert.Equal(4, _endpoint.Opens);
        Assert.NotNull(connection.ErrorMessage);
        Assert.Equal([ConnectionState.Connecting, ConnectionState.Failed], _states);
    });

    [Fact]
    public Task RefusedOnce_ConnectsAtTheSecondAttempt() => OnUiThread(async connection =>
    {
        _endpoint.Open = (attempt, _) => attempt == 1 ? throw new IOException("busy") : ScriptedEndpoint.Opened(Healthy());
        connection.Start();
        await _clock.PassAsync(Seconds(0.8));
        await _clock.PassAsync(Seconds(2));
        await _clock.PassAsync(Settle);
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Connected, "connected");
        Assert.Equal("WH-1000XM4", connection.Session!.Identity.ModelName);
        Assert.Null(connection.ErrorMessage);
    });

    [Fact]
    public Task StaysRefused_BacksOffToOnceAMinute() => OnUiThread(async connection =>
    {
        connection.Start();
        foreach (double pause in new[] { 3, 10, 30, 60, 60 })
        {
            foreach (double delay in new[] { 0.8, 2, 2, 2 }) await _clock.PassAsync(Seconds(delay));
            await _clock.PassAsync(Seconds(pause));
        }
        Assert.Equal(20, _endpoint.Opens);
    });

    [Fact]
    public Task OpeningThatNeverFinishes_IsGivenUpAfterTwentySeconds() => OnUiThread(async connection =>
    {
        _endpoint.Open = async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        };
        connection.Start();
        foreach (double delay in new[] { 0.8, 2, 2, 2 })
        {
            await _clock.PassAsync(Seconds(delay));
            await _clock.PassAsync(Seconds(20));
        }
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Failed, "failed");
    });

    [Fact]
    public Task BluetoothLinkLost_WhileOpening_StopsTrying() => OnUiThread(async connection =>
    {
        connection.Start();
        await _clock.ArmedAsync(Seconds(0.8));
        _endpoint.SetConnected(false);
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Disconnected, "disconnected");
        await _clock.IdleAsync();
        Assert.Equal(0, _endpoint.Opens);
    });

    [Fact]
    public Task BluetoothLinkLost_DuringTheHandshake_ClosesTheChannel() => OnUiThread(async connection =>
    {
        var silent = new ScriptedTransport();
        _endpoint.Open = (_, _) => ScriptedEndpoint.Opened(silent);
        connection.Start();
        await _clock.PassAsync(Seconds(0.8));
        await _clock.PassAsync(Settle);
        await silent.NextFrameAsync();

        _endpoint.SetConnected(false);
        await silent.Disposed.WaitAsync(Seconds(5));
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Disconnected, "disconnected");
        Assert.DoesNotContain(ConnectionState.Failed, _states);
        Assert.Null(connection.Session);
    });

    [Fact]
    public Task DeviceThatNeverAnswers_FailsAndTriesAgain() => OnUiThread(async connection =>
    {
        var silent = new ScriptedTransport();
        _endpoint.Open = (attempt, _) => ScriptedEndpoint.Opened(attempt == 1 ? silent : Healthy());
        connection.Start();
        await _clock.PassAsync(Seconds(0.8));
        await _clock.PassAsync(Settle);
        await _clock.PassAsync(Reply);
        await _clock.PassAsync(Reply);
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Failed, "failed");
        await silent.Disposed.WaitAsync(Seconds(5));

        await _clock.PassAsync(Seconds(3));
        await ConnectedAsync(connection);
    });

    [Fact]
    public Task ChannelClosedByTheDevice_SaysWhyAndReconnects() => OnUiThread(async connection =>
    {
        var channels = new List<ScriptedTransport>();
        _endpoint.Open = (_, _) =>
        {
            channels.Add(Healthy());
            return ScriptedEndpoint.Opened(channels[^1]);
        };
        connection.Start();
        await ConnectedAsync(connection);

        channels[0].Close();
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Failed, "failed");
        Assert.Contains("another app", connection.ErrorMessage);

        await _clock.PassAsync(Seconds(3));
        await ConnectedAsync(connection);
        Assert.Equal(2, channels.Count);
        Assert.Null(connection.ErrorMessage);
    });

    [Fact]
    public Task DeviceGoesAwayAndComesBack_ConnectsAgain() => OnUiThread(async connection =>
    {
        _endpoint.Open = (_, _) => ScriptedEndpoint.Opened(Healthy());
        connection.Start();
        await ConnectedAsync(connection);
        _endpoint.SetConnected(false);
        await Eventually.TrueAsync(() => connection.State == ConnectionState.Disconnected, "disconnected");
        _endpoint.SetConnected(true);
        await ConnectedAsync(connection);
        Assert.Equal([ConnectionState.Connecting, ConnectionState.Connected, ConnectionState.Disconnected,
            ConnectionState.Connecting, ConnectionState.Connected], _states);
    });

    [Fact]
    public Task ConnectingTwice_OpensOneChannel() => OnUiThread(async connection =>
    {
        _endpoint.Open = (_, _) => ScriptedEndpoint.Opened(Healthy());
        var first = connection.ConnectAsync();
        await connection.ConnectAsync(); // returns at once
        await ConnectedAsync(connection);
        await first;
        await connection.ConnectAsync();
        Assert.Equal(1, _endpoint.Opens);
    });

    [Fact]
    public Task RetryNow_DoesNotWaitForTheBackOff() => OnUiThread(async connection =>
    {
        connection.Start();
        foreach (double delay in new[] { 0.8, 2, 2, 2 }) await _clock.PassAsync(Seconds(delay));
        await _clock.ArmedAsync(Seconds(3));

        _endpoint.Open = (_, _) => ScriptedEndpoint.Opened(Healthy());
        var retry = connection.RetryNowAsync();
        await ConnectedAsync(connection);
        await retry;
        await _clock.IdleAsync(); // the scheduled reconnect is gone
    });

    [Fact]
    public Task Messages_ArriveOnTheUiThread() => OnUiThread(async connection =>
    {
        var device = Healthy();
        _endpoint.Open = (_, _) => ScriptedEndpoint.Opened(device);
        int ui = Environment.CurrentManagedThreadId;
        var arrived = new List<(int Thread, string Message)>();
        connection.MessageReceived += m => arrived.Add((Environment.CurrentManagedThreadId, m.ToString()));
        connection.Start();
        await ConnectedAsync(connection);
        device.Send(FrameType.ControlTable1, 0x69, 0x17, 0x01);
        await Eventually.TrueAsync(() => arrived.Any(a => a.Message == "T1 691701"), "the notification");
        Assert.All(arrived, a => Assert.Equal(ui, a.Thread));
    });

    [Fact]
    public Task Disposing_ClosesTheChannelAndIgnoresTheDevice() => OnUiThread(async connection =>
    {
        var device = Healthy();
        _endpoint.Open = (_, _) => ScriptedEndpoint.Opened(device);
        connection.Start();
        await ConnectedAsync(connection);
        await connection.DisposeAsync();
        await device.Disposed.WaitAsync(Seconds(5));
        _endpoint.SetConnected(true);
        await connection.ConnectAsync();
        Assert.Equal((ConnectionState.Disconnected, 1), (connection.State, _endpoint.Opens));
    });
}
