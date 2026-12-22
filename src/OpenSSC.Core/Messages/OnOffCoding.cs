namespace OpenSSC.Core.Messages;

/// <summary>
/// The two ways the protocol encodes on/off (spec §4.9). Generation 2 settings use 0x00 = on and
/// 0x01 = off; generation 1, and a few generation-2 fields such as the noise-control effect byte,
/// use 0x00 = off and 0x01 = on.
/// </summary>
public enum OnOffCoding
{
    /// <summary>0x00 = on, 0x01 = off (shared generation-2 coding).</summary>
    ZeroIsOn,
    /// <summary>0x00 = off, 0x01 = on (generation 1 and effect bytes).</summary>
    OneIsOn,
}

public static class OnOff
{
    public static byte Encode(bool on, OnOffCoding coding) => coding switch
    {
        OnOffCoding.ZeroIsOn => on ? (byte)0x00 : (byte)0x01,
        _ => on ? (byte)0x01 : (byte)0x00,
    };

    /// <summary>Returns null for values outside the two-value coding.</summary>
    public static bool? Decode(byte value, OnOffCoding coding) => (value, coding) switch
    {
        (0x00, OnOffCoding.ZeroIsOn) => true,
        (0x01, OnOffCoding.ZeroIsOn) => false,
        (0x00, OnOffCoding.OneIsOn) => false,
        (0x01, OnOffCoding.OneIsOn) => true,
        _ => null,
    };

    /// <summary>Generation-2 availability fields: 0x00 available, 0x01 unavailable.</summary>
    public static bool IsAvailable(byte value) => value == 0x00;
}
