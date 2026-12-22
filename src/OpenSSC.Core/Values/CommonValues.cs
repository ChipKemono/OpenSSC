namespace OpenSSC.Core.Values;

/// <summary>Charging state shared by every battery message (spec §5.2).</summary>
public enum ChargingState : byte
{
    NotCharging = 0x00,
    Charging = 0x01,
    Unknown = 0x02,
    Full = 0x03,
}

/// <summary>Shared values from spec §5.2 and §5.9.</summary>
public static class CommonValues
{
    /// <summary>Active audio codec codes (both generations; LC3 is generation 2 only).</summary>
    public static string CodecName(byte code) => code switch
    {
        0x00 => "Negotiating",
        0x01 => "SBC",
        0x02 => "AAC",
        0x10 => "LDAC",
        0x20 => "aptX",
        0x21 => "aptX HD",
        0x30 => "LC3",
        _ => "Other",
    };

    /// <summary>
    /// The upscaling engine a device reports in its upscaling indicator (spec §5.2 "upscaling
    /// variant"; the four codes are Sony's DSEE generations, 0x02 being the machine-learning one).
    /// </summary>
    public static string? UpscalingName(byte variant) => variant switch
    {
        0x00 => "DSEE HX",
        0x01 => "DSEE",
        0x02 => "DSEE Extreme",
        0x03 => "DSEE Ultimate",
        _ => null,
    };

    /// <summary>Upscaling indicator effect state (generation 2 common group, sub-function 0x03).</summary>
    public static string UpscalingState(byte state) => state switch
    {
        0x01 => "Upscaling active",
        0x02 => "Upscaling not active for this stream",
        _ => "Upscaling off",
    };

    /// <summary>Product series (device-information sub-function 0x03).</summary>
    public static string SeriesName(byte code) => code switch
    {
        0x00 => "No series",
        0x10 => "Bass-focused series",
        0x11 => "High-power bass series",
        0x20 => "Colour lifestyle series",
        0x30 => "Premium series",
        0x40 => "Sports series",
        0x50 => "Casual series",
        0x60 => "Open-design earbuds",
        0x70 => "Neckband",
        0x80 => "Other product line",
        0x90 => "Gaming",
        _ => $"Series 0x{code:X2}",
    };

    public const byte HighPowerBassSeries = 0x11;
}
