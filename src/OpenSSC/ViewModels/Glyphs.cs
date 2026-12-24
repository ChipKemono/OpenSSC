using OpenSSC.Core.Catalog;

namespace OpenSSC.ViewModels;

/// <summary>
/// Icon code points used across the app, by meaning. On Windows they come from Segoe Fluent Icons. That
/// font may not be shipped with OpenSSC, so elsewhere FluentAvalonia's icon font takes its place. It has
/// the same code points but not every icon; <see cref="Pick"/> names a similar one where it has none.
/// </summary>
public static class Glyphs
{
    public const string Headphones = "";
    public const string Earbuds = "";
    public static readonly string Speaker = Pick("\uE7F5", "\uE995");
    public const string Television = "";
    public const string Bluetooth = "";
    public const string Settings = "";
    public const string AdvancedSettings = "";
    public const string Equalizer = "";
    public static readonly string Slider = Pick("\uF4C3", "\uE9E9");
    public const string Lightbulb = "";
    public const string Palette = "";
    public const string Volume = "";
    public const string Microphone = "";
    public const string Power = "";
    public const string Play = "";
    public const string Pause = "";
    public const string Next = "";
    public const string Previous = "";
    public const string Phone = "";
    public static readonly string Computer = Pick("\uE977", "\uE7FB");
    public const string Laptop = "";
    public const string Tablet = "";
    public const string Music = "";
    public const string MusicNote = "";
    public static readonly string Devices = Pick("\uE772", "\uE975");
    public const string Diagnostic = "";
    public const string Info = "";
    public const string Warning = "";
    public const string Sync = "";
    public const string Call = "";
    public const string Globe = "";
    public const string Language = "";
    public const string Timer = "";
    public const string Shield = "";
    public const string Link = "";
    public const string Usb = "";
    public const string Reset = "";
    public const string Touch = "";
    public static readonly string Vibrate = Pick("\uE877", "\uE9D9");
    public static readonly string Spatial = Pick("\uEBD2", "\uEB44");
    public static readonly string Ambient = Pick("\uE95A", "\uEFA9");
    public const string Leaf = "";
    public static readonly string Standby = Pick("\uF4BD", "\uE708");
    public const string Bell = "";
    public const string Conversation = "";
    public const string Eye = "";
    public const string Gesture = "";
    public const string Shuffle = "";
    public const string Swap = "";
    public static readonly string Network = Pick("\uEC26", "\uE701");
    public const string Game = "";
    public const string Bolt = "";
    public const string Thermometer = "";
    public const string Input = "";

    private static readonly string FullAndCharging = Pick("\uEA93", "\uE83F");

    private static string Pick(string segoe, string other) => OperatingSystem.IsWindows() ? segoe : other;

    /// <summary>The glyph for a kind of device, from its catalogue category.</summary>
    public static string ForCategory(DeviceCategory? category) => category switch
    {
        DeviceCategory.Earbuds => Earbuds,
        DeviceCategory.Speaker or DeviceCategory.PartySpeaker => Speaker,
        DeviceCategory.WearableSpeaker or DeviceCategory.Soundbar or DeviceCategory.AudioSystem => Speaker,
        _ => Headphones,
    };

    /// <summary>Battery glyph for a level, in steps of ten, with the charging variants.</summary>
    public static string Battery(int level, bool charging)
    {
        int step = Math.Clamp((int)Math.Round(level / 10.0), 0, 10);
        if (charging)
            return step switch { 10 => FullAndCharging, 9 => "", _ => ((char)(0xE85A + step)).ToString() };
        return step == 10 ? "" : ((char)(0xE850 + step)).ToString();
    }

    /// <summary>Glyph for a host from its Bluetooth class-of-device major class.</summary>
    public static string ForClassOfDevice(uint classOfDevice) => ((classOfDevice >> 8) & 0x1F) switch
    {
        0x01 => Laptop,
        0x02 => Phone,
        0x04 => Music,
        0x05 => Devices,
        _ => Bluetooth,
    };
}
