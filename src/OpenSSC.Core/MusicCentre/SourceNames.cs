namespace OpenSSC.Core.MusicCentre;

/// <summary>Names of the sources a Music Centre device can play.</summary>
internal static class SourceNames
{
    /// <summary>Tandem source codes. Null for codes that aren't sources a person would pick.</summary>
    public static string? Tandem(byte code) => code switch
    {
        0x01 => "Radio",
        0x02 => "USB",
        0x03 => "SensMe",
        0x04 => "CD",
        0x05 => "Audio in",
        0x07 => "DAB radio",
        0x08 => "SiriusXM",
        0x09 => "HD Radio",
        0x0B => "Bluetooth",
        0x0C => "USB video",
        0x0D => "iPod",
        0x0E => "Walkman",
        0x10 => "FM radio",
        0x11 => "AM radio",
        0x12 => "USB DAC",
        0x13 => "Disc",
        0x14 => "Game",
        0x15 => "Satellite / cable",
        0x16 => "Video",
        0x17 => "TV",
        0x18 => "HDMI",
        0x19 => "Analogue",
        0x1A => "Coaxial",
        0x1B => "Optical",
        0x1C => "AirPlay",
        0x1D => "Source",
        0x1E => "Home network",
        0x1F => "Spotify",
        0x20 => "Google Cast",
        0x21 => "Music services",
        0x22 => "USB-A",
        0x23 => "Alexa",
        0x24 => "S-Cast",
        _ => null,
    };

    /// <summary>MC1 function codes that act as sources.</summary>
    public static string Mc1(byte function) => function switch
    {
        0x11 => "Spotify",
        0x12 => "Google Cast",
        0x13 => "Alexa",
        0x15 => "Google Home",
        0x16 => "Home network",
        0x17 => "Bluetooth",
        0x18 or 0x19 => "Bluetooth LE Audio",
        >= 0xA0 and <= 0xA3 => $"HDMI {function - 0x9F}",
        _ => $"Source 0x{function:X2}",
    };
}
