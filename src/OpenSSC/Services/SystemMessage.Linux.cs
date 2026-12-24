using Tmds.DBus.Protocol;

namespace OpenSSC.Services;

/// <summary>A desktop notification, for when there is no user interface. Also on standard error, for who started OpenSSC from a terminal.</summary>
internal static class SystemMessage
{
    private const string Service = "org.freedesktop.Notifications";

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
        await connection.CallMethodAsync(CreateMessage());

        MessageBuffer CreateMessage()
        {
            using var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Service, "/org/freedesktop/Notifications", Service, "Notify", "susssasa{sv}i");
            writer.WriteString("OpenSSC");
            writer.WriteUInt32(0); // doesn't replace an earlier one
            writer.WriteString("dialog-error");
            writer.WriteString("OpenSSC");
            writer.WriteString(text);
            writer.WriteArray(Array.Empty<string>());
            writer.WriteDictionary(new Dictionary<string, VariantValue> { ["urgency"] = (byte)2 }); // stays until it is read
            writer.WriteInt32(-1);
            return writer.CreateMessage();
        }
    }
}
