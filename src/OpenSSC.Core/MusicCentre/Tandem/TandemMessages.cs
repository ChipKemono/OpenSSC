namespace OpenSSC.Core.MusicCentre.Tandem;

/// <summary>
/// Message IDs of the Tandem protocol (frame type 0x00), byte 0 of every payload. Only the ones
/// OpenSSC uses are named; see docs/MUSIC-CENTRE-PROTOCOL.md for the layouts.
/// </summary>
internal static class TandemMessage
{
    // Opening a session
    public const byte ConnectRequest = 0x00;
    public const byte Clock = 0x01;
    public const byte LinkComplete = 0x03;
    public const byte RestartRequest = 0x04;
    public const byte HostSettings = 0x05;
    public const byte SoundCapability = 0x06;
    public const byte GeneralInfo = 0x07;
    public const byte SystemCapability = 0x0C;
    public const byte Rename = 0x0E;
    public const byte InitialLink = 0x0F;
    public const byte LauncherStatus = 0x10;
    public const byte CommonInfo = 0x1E;
    public const byte DisconnectRequest = 0x1F;

    // Source
    public const byte SelectSource = 0x30;
    public const byte SourceNotify = 0x31;
    public const byte CurrentSourceQuery = 0x35;
    public const byte CurrentSourceReply = 0x36;

    // Battery
    public const byte BatteryQuery = 0x66;
    public const byte BatteryReply = 0x67;
    public const byte BatteryNotify = 0x68;

    // Sound
    public const byte SoundQuery = 0x91;
    public const byte SoundReply = 0x92;
    public const byte SoundSet = 0x93;
    public const byte SoundChanged = 0x94;

    // System settings
    public const byte SystemQuery = 0xF2;
    public const byte SystemReply = 0xF3;
    public const byte SystemSet = 0xF4;
    public const byte SystemChanged = 0xF5;
}

/// <summary>Values of the second byte of sound messages.</summary>
internal static class SoundType
{
    public const byte SupportedCategories = 0x00;
    public const byte Volume = 0x01;
    public const byte Subwoofer = 0x02;
    public const byte Mute = 0x03;
    public const byte Rear = 0x04;
    public const byte Equaliser = 0x10;
    public const byte SoundMode = 0x11;
    public const byte SoundField = 0x12;
    public const byte Whole = 0x20;
}

/// <summary>Values of the second byte of system-setting messages.</summary>
internal static class SystemType
{
    public const byte SupportedCategories = 0x00;
    public const byte SpeakerSetup = 0x10;
    public const byte Display = 0x11;
    public const byte PowerStatus = 0x12;
    public const byte ClockTimer = 0x13;
    public const byte Whole = 0x20;
    public const byte System = 0x31;
    public const byte Lighting = 0x33;
}

/// <summary>How a setting is edited, from its description.</summary>
internal static class SelectType
{
    public const byte List = 0x00;
    public const byte OnOff = 0x01;
    public const byte Picker = 0x02;
    public const byte WarpSlider = 0x03;
    public const byte LateralSlider = 0x04;
    public const byte PlusMinus = 0x05;
    public const byte MultiItemList = 0x06;
    public const byte DescribedList = 0x07;
    public const byte DescribedListWithDialog = 0x08;
    public const byte EqualiserBands = 0x10;
    public const byte HighMidLow = 0x12;
    public const byte Execute = 0x20;
    public const byte Label = 0x21;
    public const byte ListWithCaution = 0x22;
    public const byte TimeZone = 0x31;
    public const byte JogDial = 0x32;
}

/// <summary>The layout of the value in a set or a reply.</summary>
internal static class ValueType
{
    public const byte None = 0x00;
    public const byte OnOff = 0x01;
    public const byte Int16 = 0x02;
    public const byte WarpSlider = 0x03;
    public const byte LateralSlider = 0x04;
    public const byte PlusMinus = 0x05;
    public const byte AllBands = 0x10;
    public const byte OneBand = 0x11;
    public const byte HighMidLow = 0x12;
    public const byte Execute = 0x20;
    public const byte Label = 0x21;
    public const byte Caution = 0x22;
    public const byte TimeZone = 0x31;
    public const byte JogDial = 0x32;
}
