using Tmds.DBus.Protocol;

namespace OpenSSC.Services;

/// <summary>
/// Whether there is a place for OpenSSC's icon. Some desktops have none, such as GNOME without an
/// extension. A window that is only hidden would then be hard to get back.
/// </summary>
public static class SystemTray
{
    private const string Watcher = "org.kde.StatusNotifierWatcher", Bus = "org.freedesktop.DBus";

    private static DBusConnection? _connection;
    private static volatile bool _isAvailable = true;

    public static bool IsAvailable => _isAvailable;

    /// <summary>Finds out, and keeps following it: a panel can start after OpenSSC, or restart.</summary>
    public static Task WatchAsync() => WatchAsync(DBusAddress.Session);

    internal static async Task WatchAsync(string? address)
    {
        if (address is null)
        {
            _isAvailable = false;
            return;
        }
        _connection?.Dispose();
        _connection = new DBusConnection(address);
        await _connection.ConnectAsync().ConfigureAwait(false);
        await _connection.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Sender = Bus, Interface = Bus, Member = "NameOwnerChanged", Arg0 = Watcher },
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.ReadString(); // the name
                reader.ReadString(); // its old owner
                return reader.ReadString().Length > 0;
            },
            static (Notification<bool> hasOwner) =>
            {
                if (hasOwner.HasValue) _isAvailable = hasOwner.Value;
            },
            emitOnCapturedContext: false, ObserverFlags.None).ConfigureAwait(false);
        _isAvailable = await _connection.CallMethodAsync(AskForOwner(_connection), static (message, _) => message.GetBodyReader().ReadBool()).ConfigureAwait(false);
    }

    /// <summary>For tests, which share this state: back to how it was before <see cref="WatchAsync()"/>.</summary>
    internal static void StopWatching()
    {
        _connection?.Dispose();
        _connection = null;
        _isAvailable = true;
    }

    private static MessageBuffer AskForOwner(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Bus, "/org/freedesktop/DBus", Bus, "NameHasOwner", "s");
        writer.WriteString(Watcher);
        return writer.CreateMessage();
    }
}
