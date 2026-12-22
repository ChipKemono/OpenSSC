using OpenSSC.Core.Catalog;

namespace OpenSSC.ViewModels;

/// <summary>Segoe Fluent Icons code points used across the app, by meaning.</summary>
public static class Glyphs
{
    public const string Headphones = "";
    public const string Earbuds = "";
    public const string Speaker = "";
    public const string Television = "";
    public const string Bluetooth = "";
    public const string Settings = "";
    public const string AdvancedSettings = "";
    public const string Equalizer = "";
    public const string Slider = "";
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
    public const string Computer = "";
    public const string Laptop = "";
    public const string Tablet = "";
    public const string Music = "";
    public const string MusicNote = "";
    public const string Devices = "";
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
    public const string Vibrate = "";
    public const string Spatial = "";
    public const string Ambient = "";
    public const string Leaf = "";
    public const string Standby = "";
    public const string Bell = "";
    public const string Conversation = "";
    public const string Eye = "";
    public const string Gesture = "";
    public const string Shuffle = "";
    public const string Swap = "";
    public const string Network = "";
    public const string Game = "";
    public const string Bolt = "";
    public const string Thermometer = "";
    public const string Input = "";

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
            return step switch { 10 => "", 9 => "", _ => ((char)(0xE85A + step)).ToString() };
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
