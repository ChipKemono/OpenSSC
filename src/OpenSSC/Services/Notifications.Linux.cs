using Tmds.DBus.Protocol;

namespace OpenSSC.Services;

/// <summary>The desktop's notification service (freedesktop.org Desktop Notifications).</summary>
internal static class Notifications
{
    public const string Service = "org.freedesktop.Notifications";
    public const string Path = "/org/freedesktop/Notifications";

    public const byte Normal = 1, Critical = 2;

    /// <param name="replaces">The notification it takes the place of, or 0.</param>
    /// <param name="actions">Pairs of a key and a label. The key "default" is a click on the notification.</param>
    /// <param name="isTransient">It isn't kept in the desktop's list of past notifications.</param>
    public static MessageBuffer CreateNotify(DBusConnection connection, uint replaces, string icon, string title, string body, string[] actions, byte urgency, bool isTransient)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Path, Service, "Notify", "susssasa{sv}i");
        writer.WriteString("OpenSSC");
        writer.WriteUInt32(replaces);
        writer.WriteString(icon);
        writer.WriteString(title);
        writer.WriteString(body);
        writer.WriteArray(actions);
        writer.WriteDictionary(new Dictionary<string, VariantValue> { ["urgency"] = urgency, ["transient"] = isTransient });
        writer.WriteInt32(-1); // for as long as the desktop shows notifications
        return writer.CreateMessage();
    }
}
