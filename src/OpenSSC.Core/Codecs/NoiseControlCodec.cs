using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Codecs;

public enum NoiseMode
{
    NoiseCancelling,
    Ambient,
    Off,
}

/// <summary>Which controls a noise-control layout offers.</summary>
[Flags]
public enum NoiseFeatures
{
    None = 0,
    NoiseCancelling = 1,
    Ambient = 2,
    AmbientLevel = 4,
    VoiceFocus = 8,
    Strength = 16,
    Adaptation = 32,
}

/// <summary>Decoded noise-control parameter. Raw values are kept for writing back.</summary>
public sealed record NoiseControlState(
    byte Layout,
    NoiseFeatures Features,
    NoiseMode Mode,
    bool ChangeInProgress,
    bool VoiceFocus,
    int AmbientLevel,
    byte? Strength,
    byte? AdaptationState,
    byte? AdaptationSensitivity);

/// <summary>What the user wants; null fields are left as the device last reported them.</summary>
public sealed record NoiseControlRequest(
    NoiseMode Mode,
    bool? VoiceFocus = null,
    int? AmbientLevel = null,
    byte? Strength = null,
    byte? AdaptationState = null,
    byte? AdaptationSensitivity = null);

/// <summary>
/// Noise and ambient control (spec §4.9): parameter query 0x66, reply 0x67, set 0x68,
/// notification 0x69, in table 1 for both generations. The sub-function is the layout.
/// <para>
/// Writes edit the last payload the device sent, so bytes this codec does not interpret are
/// returned unchanged. Layout 0x17 is confirmed on hardware (WH-1000XM5); the others follow the
/// public layout descriptions.
/// </para>
/// </summary>
public static class NoiseControlCodec
{
    public const byte Group = MessageGroups.Gen2Table1.NoiseControl;
    public static readonly byte ParameterQueryId = Group + (byte)Operation.ParameterQuery;
    public static readonly byte ParameterSetId = Group + (byte)Operation.ParameterSet;
    public static readonly byte ParameterNotifyId = Group + (byte)Operation.ParameterNotify;

    /// <summary>Generation-2 capability ID → layout selector (spec §5.1; inferred by matching definitions).</summary>
    public static byte? Gen2LayoutFor(byte capability) => capability switch
    {
        0x61 => 0x01,
        0x64 => 0x13,
        0x65 => 0x14,
        0x66 => 0x21,
        0x67 => 0x22,
        0x6A => 0x16,
        0x6B => 0x17,
        0x6C => 0x18,
        0x6D => 0x19,
        _ => null,
    };

    /// <summary>Generation-1 capability ID → layout selector.</summary>
    public static byte? Gen1LayoutFor(byte capability) => capability switch
    {
        0x61 => 0x01,
        0x62 => 0x02,
        0x63 => 0x03,
        _ => null,
    };

    /// <summary>Layouts this codec can read and write.</summary>
    public static bool IsSupportedLayout(ProtocolGeneration generation, byte layout) => generation == ProtocolGeneration.Gen2
        ? layout is 0x01 or 0x13 or 0x14 or 0x16 or 0x17 or 0x18 or 0x19 or 0x21 or 0x22
        : layout is 0x01 or 0x02 or 0x03;

    public static byte[] Query(byte layout) => [ParameterQueryId, layout];

    public static bool IsParameter(ProtocolMessage m) =>
        m.Table == ControlTable.Table1 && m.Id is Group + (byte)Operation.ParameterReply or Group + (byte)Operation.ParameterNotify;

    public static NoiseControlState? Decode(ProtocolMessage m, ProtocolGeneration generation)
    {
        if (!IsParameter(m) || m.SubFunction is not { } layout) return null;
        return generation == ProtocolGeneration.Gen2 ? DecodeGen2(m, layout) : DecodeGen1(m, layout);
    }

    private static NoiseControlState? DecodeGen2(ProtocolMessage m, byte layout)
    {
        if (!m.HasBytes(5)) return null;
        bool inProgress = m[2] == 0x00;
        bool effectOn = m[3] == 0x01;
        const NoiseFeatures ambientSet = NoiseFeatures.Ambient | NoiseFeatures.AmbientLevel | NoiseFeatures.VoiceFocus;

        switch (layout)
        {
            case 0x01:
            {
                bool ncOn = m[4] == 0x00;
                return new(layout, NoiseFeatures.NoiseCancelling, effectOn && ncOn ? NoiseMode.NoiseCancelling : NoiseMode.Off,
                    inProgress, false, 0, null, null, null);
            }
            case 0x13 when m.HasBytes(7):
            {
                bool ncOn = m[4] == 0x00;
                return new(layout, NoiseFeatures.NoiseCancelling | ambientSet,
                    !effectOn ? NoiseMode.Off : ncOn ? NoiseMode.NoiseCancelling : NoiseMode.Ambient,
                    inProgress, m[5] == 0x01, m[6], null, null, null);
            }
            case 0x14 when m.HasBytes(7):
                return new(layout, NoiseFeatures.NoiseCancelling | NoiseFeatures.Strength | ambientSet,
                    !effectOn ? NoiseMode.Off : m[4] != 0x00 ? NoiseMode.NoiseCancelling : NoiseMode.Ambient,
                    inProgress, m[5] == 0x01, m[6], m[4] != 0x00 ? m[4] : null, null, null);
            case 0x16 when m.HasBytes(8):
                return new(layout, NoiseFeatures.NoiseCancelling | NoiseFeatures.Strength | ambientSet,
                    ModeFromSelect(effectOn, m[4]), inProgress, m[6] == 0x01, m[7], m[5], null, null);
            case 0x17 or 0x18 when m.HasBytes(7):
                return new(layout, NoiseFeatures.NoiseCancelling | ambientSet,
                    ModeFromSelect(effectOn, m[4]), inProgress, m[5] == 0x01, m[6], null, null, null);
            case 0x19 when m.HasBytes(9):
                return new(layout, NoiseFeatures.NoiseCancelling | ambientSet | NoiseFeatures.Adaptation,
                    ModeFromSelect(effectOn, m[4]), inProgress, m[5] == 0x01, m[6], null, m[7], m[8]);
            case 0x21 when m.HasBytes(6):
                return new(layout, NoiseFeatures.Ambient | NoiseFeatures.VoiceFocus,
                    effectOn && m[5] == 0x00 ? NoiseMode.Ambient : NoiseMode.Off, inProgress, m[4] == 0x01, 0, null, null, null);
            case 0x22 when m.HasBytes(6):
                return new(layout, ambientSet,
                    effectOn ? NoiseMode.Ambient : NoiseMode.Off, inProgress, m[4] == 0x01, m[5], null, null, null);
            default:
                return null;
        }
    }

    private static NoiseMode ModeFromSelect(bool effectOn, byte select) =>
        !effectOn ? NoiseMode.Off : select == 0x01 ? NoiseMode.Ambient : NoiseMode.NoiseCancelling;

    /// <summary>
    /// Generation 1: [2] effect state (0x00 off, 0x01 on, 0x10 adjusting, 0x11 adjusted),
    /// [3] NC setting kind, [4] NC value, [5] ambient kind, [6] voice focus, [7] ambient level.
    /// </summary>
    private static NoiseControlState? DecodeGen1(ProtocolMessage m, byte layout)
    {
        if (!m.HasBytes(5)) return null;
        bool effectOn = m[2] != 0x00;
        bool ncActive = m[4] != 0x00;
        var features = layout switch
        {
            0x01 => NoiseFeatures.NoiseCancelling,
            0x02 => NoiseFeatures.NoiseCancelling | NoiseFeatures.Ambient | NoiseFeatures.AmbientLevel | NoiseFeatures.VoiceFocus,
            0x03 => NoiseFeatures.Ambient | NoiseFeatures.AmbientLevel | NoiseFeatures.VoiceFocus,
            _ => NoiseFeatures.None,
        };
        if (features == NoiseFeatures.None) return null;

        var mode = !effectOn ? NoiseMode.Off
            : layout == 0x03 ? NoiseMode.Ambient
            : ncActive ? NoiseMode.NoiseCancelling
            : layout == 0x01 ? NoiseMode.Off : NoiseMode.Ambient;
        return new(layout, features, mode, m[2] == 0x10, m.ByteAt(6) == 0x01, m.ByteAt(7) ?? 0, m[4], null, null);
    }

    /// <summary>Builds a set message from the last payload the device sent.</summary>
    public static byte[] Encode(ProtocolMessage last, ProtocolGeneration generation, NoiseControlRequest request) =>
        generation == ProtocolGeneration.Gen2 ? EncodeGen2(last, request) : EncodeGen1(last, request);

    private static byte[] EncodeGen2(ProtocolMessage last, NoiseControlRequest r)
    {
        var p = (byte[])last.Payload.Clone();
        p[0] = ParameterSetId;
        p[2] = 0x01;                                  // change complete
        p[3] = r.Mode == NoiseMode.Off ? (byte)0x00 : (byte)0x01;
        bool nc = r.Mode == NoiseMode.NoiseCancelling;
        bool ambient = r.Mode == NoiseMode.Ambient;

        void Set(int offset, byte? value)
        {
            if (value is { } v && offset < p.Length) p[offset] = v;
        }
        byte? Voice() => r.VoiceFocus is { } v ? (v ? (byte)0x01 : (byte)0x00) : null;
        byte? Level() => r.AmbientLevel is { } l ? (byte)Math.Clamp(l, 0, 255) : null;

        switch (p[1])
        {
            case 0x01:
                Set(4, nc ? (byte)0x00 : (byte)0x01);
                break;
            case 0x13:
                if (r.Mode != NoiseMode.Off) Set(4, nc ? (byte)0x00 : (byte)0x01);
                Set(5, Voice());
                Set(6, Level());
                break;
            case 0x14:
                if (nc) Set(4, r.Strength ?? (p[4] != 0x00 ? p[4] : (byte)0x02));
                else if (ambient) Set(4, 0x00);
                Set(5, Voice());
                Set(6, Level());
                break;
            case 0x16:
                if (r.Mode != NoiseMode.Off) Set(4, ambient ? (byte)0x01 : (byte)0x00);
                Set(5, r.Strength);
                Set(6, Voice());
                Set(7, Level());
                break;
            case 0x17 or 0x18 or 0x19:
                if (r.Mode != NoiseMode.Off) Set(4, ambient ? (byte)0x01 : (byte)0x00);
                Set(5, Voice());
                Set(6, Level());
                Set(7, r.AdaptationState);
                Set(8, r.AdaptationSensitivity);
                break;
            case 0x21:
                Set(4, Voice());
                Set(5, ambient ? (byte)0x00 : (byte)0x01);
                break;
            case 0x22:
                Set(4, Voice());
                Set(5, Level());
                break;
        }
        return p;
    }

    private static byte[] EncodeGen1(ProtocolMessage last, NoiseControlRequest r)
    {
        var p = (byte[])last.Payload.Clone();
        if (p.Length < 8 && last.SubFunction != 0x01) Array.Resize(ref p, 8);
        p[0] = ParameterSetId;

        switch (r.Mode)
        {
            case NoiseMode.Off:
                p[2] = 0x00;
                break;
            case NoiseMode.NoiseCancelling:
                p[2] = 0x11;
                // Kind 0x02 is single/dual strength: dual (0x02) is full noise cancelling.
                p[4] = p[3] == 0x02 ? (byte)0x02 : (byte)0x01;
                if (p.Length > 7) p[7] = 0x00;    // public traffic sends level 0 while cancelling
                break;
            case NoiseMode.Ambient:
                p[2] = 0x11;
                if (last.SubFunction != 0x03) p[4] = 0x00;
                break;
        }
        if (p.Length > 6 && r.VoiceFocus is { } voice) p[6] = voice ? (byte)0x01 : (byte)0x00;
        if (p.Length > 7 && r.Mode == NoiseMode.Ambient)
            p[7] = (byte)Math.Clamp(r.AmbientLevel ?? (p[7] == 0 ? 10 : p[7]), 1, 20);
        return p;
    }
}
