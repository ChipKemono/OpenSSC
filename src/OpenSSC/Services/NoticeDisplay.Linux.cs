using System.Threading.Channels;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Diagnostics;
using OpenSSC.ViewModels;
using Tmds.DBus.Protocol;

namespace OpenSSC.Services;

/// <summary>
/// Shows notices about devices, as notifications of the desktop. A window of our own doesn't work
/// well here: on Wayland a program can neither place one nor keep it above the others.
/// </summary>
public sealed class NoticeDisplay : IDisposable
{
    private readonly Action _open;
    private readonly string? _address;

    /// <summary>One after the other, so that a notice can take the place of the one before it.</summary>
    private readonly Channel<Request> _queue = Channel.CreateUnbounded<Request>(new() { SingleReader = true });
    private readonly CancellationTokenSource _stop = new();

    private readonly Lock _gate = new();
    /// <summary>The notifications on the screen, by what they are about.</summary>
    private readonly Dictionary<(string Device, bool IsWarning), uint> _shown = [];
    /// <summary>Every notification of ours: a desktop can offer a click on a past one, and it also reports clicks on those of other programs.</summary>
    private readonly HashSet<uint> _own = [];

    private DBusConnection? _connection;
    private string[]? _capabilities;
    private bool _failed;

    private sealed record Request(DeviceNotice Notice, string Device, DeviceCategory? Category);

    /// <param name="open">Shows OpenSSC's window, for a click on a notification. Called on another thread.</param>
    public NoticeDisplay(Action open) : this(open, DBusAddress.Session) { }

    /// <param name="address">The bus to use; for tests.</param>
    internal NoticeDisplay(Action open, string? address)
    {
        (_open, _address) = (open, address);
        RunAsync(_stop.Token).LogFailure("Showing notifications");
    }

    /// <param name="category">What kind of device it is, when that is known.</param>
    /// <param name="isOnly">Not used here: a notification always says which device it is about.</param>
    public void Show(DeviceNotice notice, string device, DeviceCategory? category, bool isOnly) =>
        _queue.Writer.TryWrite(new(notice, device, category));

    /// <summary>What a notice says below the name of the device.</summary>
    internal static string Describe(DeviceNotice notice)
    {
        string? text = notice.Text ?? notice.Kind switch
        {
            NoticeKind.Connected => "Connected",
            NoticeKind.Charging => "Charging",
            _ => null,
        };
        return string.Join(" · ", new[] { text, notice.Value }.OfType<string>());
    }

    private async Task RunAsync(CancellationToken ct)
    {
        await foreach (var request in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
        {
            try
            {
                await ShowAsync(request).WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
                _failed = false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Without a notification service there is nothing to show it with. The next one tries again.
                if (!_failed) Log.Warn($"Could not show a notification: {ex.Message}");
                _failed = true;
                Disconnect();
            }
        }
    }

    private async Task ShowAsync(Request request)
    {
        var connection = _connection ?? await ConnectAsync().ConfigureAwait(false);
        var notice = request.Notice;
        bool isWarning = notice.Kind == NoticeKind.LowBattery; // stays in the list, and nothing takes its place but the next one
        var key = (request.Device, isWarning);
        uint replaces;
        lock (_gate) replaces = _shown.GetValueOrDefault(key);

        string body = Describe(notice);
        if (_capabilities!.Contains("body-markup")) body = body.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        uint id = await connection.CallMethodAsync(
            Notifications.CreateNotify(connection, replaces, IconFor(request.Category), request.Device, body,
                _capabilities!.Contains("actions") ? ["default", "Open OpenSSC"] : [], Notifications.Normal, isTransient: !isWarning),
            (message, _) =>
            {
                // Here, before the next message is read: that can already say that it was closed.
                uint shown = message.GetBodyReader().ReadUInt32();
                lock (_gate)
                {
                    _shown[key] = shown;
                    _own.Add(shown);
                }
                return shown;
            }).ConfigureAwait(false);
        Log.Trace($"Notification {id}{(replaces == 0 ? "" : $" in place of {replaces}")}");
    }

    private async Task<DBusConnection> ConnectAsync()
    {
        if (_address is null) throw new InvalidOperationException("There is no D-Bus session bus.");
        var connection = new DBusConnection(_address);
        try
        {
            await connection.ConnectAsync().ConfigureAwait(false);
            await ListenAsync(connection, "NotificationClosed", static (message, _) => (message.GetBodyReader().ReadUInt32(), ""), (id, _) => OnClosed(id)).ConfigureAwait(false);
            await ListenAsync(connection, "ActionInvoked", static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (reader.ReadUInt32(), reader.ReadString());
            }, OnAction).ConfigureAwait(false);
            _capabilities = await connection.CallMethodAsync(AskForCapabilities(connection), static (message, _) => message.GetBodyReader().ReadArrayOfString()).ConfigureAwait(false);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
        return _connection = connection;
    }

    private static async Task ListenAsync(DBusConnection connection, string signal, MessageValueReader<(uint, string)> reader, Action<uint, string> handler) =>
        await connection.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Sender = Notifications.Service, Path = Notifications.Path, Interface = Notifications.Service, Member = signal },
            reader, (Notification<(uint Id, string Key)> received) =>
            {
                if (received.HasValue) handler(received.Value.Id, received.Value.Key);
            }, emitOnCapturedContext: false, ObserverFlags.None).ConfigureAwait(false);

    private static MessageBuffer AskForCapabilities(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Notifications.Service, Notifications.Path, Notifications.Service, "GetCapabilities");
        return writer.CreateMessage();
    }

    private void OnClosed(uint id)
    {
        lock (_gate)
            foreach (var key in _shown.Where(s => s.Value == id).Select(s => s.Key).ToList()) _shown.Remove(key);
    }

    private void OnAction(uint id, string key)
    {
        lock (_gate)
            if (!_own.Contains(id)) return;
        if (key == "default") _open();
    }

    /// <summary>Names that both Breeze and Adwaita have, the icons of KDE and GNOME.</summary>
    private static string IconFor(DeviceCategory? category) => category is null or DeviceCategory.OverEar or DeviceCategory.Earbuds or DeviceCategory.Neckband
        ? "audio-headphones-symbolic"
        : "audio-speakers-symbolic";

    private void Disconnect()
    {
        _connection?.Dispose();
        _connection = null;
        lock (_gate)
        {
            _shown.Clear();
            _own.Clear();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _queue.Writer.TryComplete();
        _connection?.Dispose();
    }
}
