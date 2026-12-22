namespace OpenSSC.Core.MusicCentre.Mc1;

/// <summary>
/// Message IDs of the MC1 protocol (frame type 0x02), byte 0 of every payload. Byte 1 is the
/// function the message is about. A reply's ID is the query's plus one.
/// </summary>
internal static class Mc1Message
{
    public const byte ProtocolQuery = 0x00;
    public const byte CapabilityQuery = 0x02;
    public const byte DeviceInfoQuery = 0x04;
    public const byte FunctionsQuery = 0x06;
    public const byte HostInfoSet = 0x08;
    public const byte HostInfoResult = 0x09;

    public const byte SourceCapabilityQuery = 0x20;
    public const byte SourceQuery = 0x26;
    public const byte SourceReply = 0x27;
    public const byte SourceSet = 0x28;
    public const byte SourceNotify = 0x29;

    public const byte SettingsCapabilityQuery = 0x30;
    public const byte SettingsStatusQuery = 0x32;
    public const byte SettingsStatusReply = 0x33;
    public const byte SettingsStatusNotify = 0x35;
    public const byte SettingsQuery = 0x36;
    public const byte SettingsReply = 0x37;
    public const byte SettingsSet = 0x38;
    public const byte SettingsNotify = 0x39;

    public const byte PowerStatusQuery = 0xC2;
    public const byte PowerStatusReply = 0xC3;
    public const byte PowerStatusNotify = 0xC5;
    public const byte PowerSet = 0xC8;

    public const byte VolumeCapabilityQuery = 0xD0;
    public const byte VolumeQuery = 0xD6;
    public const byte VolumeReply = 0xD7;
    public const byte VolumeSet = 0xD8;
    public const byte VolumeNotify = 0xD9;
}

/// <summary>Function codes, byte 1 of MC1 messages.</summary>
internal static class Mc1Function
{
    public const byte SourceChange = 0x20;
    public const byte Settings = 0x30;

    public const byte Text = 0x31;
    public const byte Boolean = 0x32;
    public const byte EnumText = 0x33;
    public const byte EnumInteger = 0x34;
    public const byte EnumFloat = 0x35;
    public const byte RangeInteger = 0x36;
    public const byte RangeFloat = 0x37;
    public const byte Execute = 0x39;

    public const byte PowerOff = 0xC0;
    public const byte Restart = 0xC1;
    public const byte Battery = 0xC2;

    public const byte MainVolume = 0xD0, SubwooferVolume = 0xD1, RearVolume = 0xD2;
    public const byte MainUpDown = 0xD3, SubwooferUpDown = 0xD4, RearUpDown = 0xD5;
    public const byte Mute = 0xD6, MuteCycle = 0xD7;
}
