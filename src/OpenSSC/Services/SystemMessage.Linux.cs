using Tmds.DBus.Protocol;

namespace OpenSSC.Services;

/// <summary>A desktop notification, for when there is no user interface. Also on standard error, for who started OpenSSC from a terminal.</summary>
internal static class SystemMessage
{
    public static void ShowError(string text)
    {
        Console.Error.WriteLine(text);
        try
        {
            if (DBusAddress.Session is { } bus) Task.Run(() => NotifyAsync(bus, text)).Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException) { /* no notification service; nothing else to tell the user with */ }
    }

    private static async Task NotifyAsync(string bus, string text)
    {
        using var connection = new DBusConnection(bus);
        await connection.ConnectAsync();
        // Critical, so it stays until it is read.
        await connection.CallMethodAsync(Notifications.CreateNotify(connection, 0, "dialog-error", "OpenSSC", text, [], Notifications.Critical, isTransient: false));
    }
}
