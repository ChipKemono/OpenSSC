namespace OpenSSC.Core.Messages;

/// <summary>
/// Function-group base IDs (spec §4.4 to §4.8). Add an <see cref="Operation"/> to a base to get
/// the message ID, or use <see cref="SettingAddress"/>.
/// </summary>
public static class MessageGroups
{
    /// <summary>Connection and identity messages, shared by both generations (spec §4.4).</summary>
    public static class Connection
    {
        public const byte ProtocolInfoQuery = 0x00;
        public const byte ProtocolInfoReply = 0x01;
        public const byte IdentityQuery = 0x02;
        public const byte IdentityReply = 0x03;
        public const byte DeviceInfoQuery = 0x04;
        public const byte DeviceInfoReply = 0x05;
        public const byte CapabilityListQuery = 0x06;
        public const byte CapabilityListReply = 0x07;
    }

    /// <summary>Generation 2, table 1 (frame type 0x0C), spec §4.5.</summary>
    public static class Gen2Table1
    {
        public const byte Common = 0x10;
        public const byte Power = 0x20;
        public const byte Firmware = 0x30;
        public const byte LeAudio = 0x40;
        public const byte Equalizer = 0x50;
        public const byte NoiseControl = 0x60;
        public const byte Sensing = 0x70;
        public const byte Calibration = 0x80;
        public const byte Alerts = 0x90;
        public const byte Playback = 0xA0;
        public const byte Spatial = 0xB0;
        public const byte Logging = 0xC0;
        public const byte GeneralSettings = 0xD0;
        public const byte Audio = 0xE0;
        public const byte System = 0xF0;
    }

    /// <summary>Generation 2, table 2 (frame type 0x0E), spec §4.6.</summary>
    public static class Gen2Table2
    {
        public const byte Power = 0x20;
        public const byte DeviceManagement = 0x30;
        public const byte VoicePrompts = 0x40;
        public const byte HearingSafety = 0x50;
        public const byte LeAudio = 0x60;
        public const byte Party = 0x70;
        public const byte System = 0xF0;
    }

    /// <summary>
    /// Generation 1, table 1 (frame type 0x0C), spec §4.7. The low range uses single-purpose IDs;
    /// from 0x40 up, the same group pattern as generation 2 applies.
    /// </summary>
    public static class Gen1Table1
    {
        public const byte BatteryQuery = 0x10;
        public const byte BatteryReply = 0x11;
        public const byte BatteryNotify = 0x13;
        public const byte UpscalingIndicatorQuery = 0x14;
        public const byte UpscalingIndicatorReply = 0x15;
        public const byte UpscalingIndicatorNotify = 0x17;
        public const byte CodecQuery = 0x18;
        public const byte CodecReply = 0x19;
        public const byte CodecNotify = 0x1B;
        public const byte PowerOff = 0x22;

        public const byte VirtualSound = 0x40;
        public const byte Equalizer = 0x50;
        public const byte NoiseControl = 0x60;
        public const byte Sensing = 0x70;
        public const byte Calibration = 0x80;
        public const byte Alerts = 0x90;
        public const byte Playback = 0xA0;
        public const byte GeneralSettings = 0xD0;
        public const byte Audio = 0xE0;
        public const byte System = 0xF0;
    }

    /// <summary>Generation 1, table 2 (frame type 0x0E), spec §4.8.</summary>
    public static class Gen1Table2
    {
        public const byte DeviceManagement = 0x30;
        public const byte VoicePrompts = 0x40;
    }
}
