using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Codecs;

/// <summary>Decoded preset-equaliser parameter. Band values are raw steps as sent by the device.</summary>
public sealed record EqualizerState(byte Preset, byte? BassMode, IReadOnlyList<int> Bands);

/// <summary>What the device says it supports; every field may be missing.</summary>
public sealed record EqualizerCapability(int? BandCount, int? Steps, IReadOnlyList<(byte Code, string? Name)>? Presets);

/// <summary>
/// Preset equaliser, both generations (spec §4.9): parameter query 0x56, reply 0x57, set 0x58,
/// notification 0x59. Layout from offset 2: preset, band count N, N raw band values. The
/// high-power-bass variant (generation 2, sub-function 0x03) inserts a bass-mode byte after the preset.
/// A set with N = 0 selects the preset only.
/// </summary>
public static class EqualizerCodec
{
    public const byte Group = MessageGroups.Gen2Table1.Equalizer;

    /// <summary>Sub-function with a bass-mode byte after the preset.</summary>
    public const byte HighPowerBassLayout = 0x03;

    public static SettingAddress Address(byte subFunction) => new(ControlTable.Table1, Group, subFunction);

    public static EqualizerState? Decode(ProtocolMessage m, ProtocolGeneration generation)
    {
        if (!m.HasBytes(4)) return null;
        bool bassMode = generation == ProtocolGeneration.Gen2 && m.SubFunction == HighPowerBassLayout;
        int countAt = bassMode ? 4 : 3;
        if (!m.HasBytes(countAt + 1)) return new EqualizerState(m[2], bassMode ? m[3] : null, []);
        int count = m[countAt];
        var bands = m.Payload.Skip(countAt + 1).Take(count).Select(b => (int)b).ToArray();
        return new EqualizerState(m[2], bassMode ? m[3] : null, bands);
    }

    public static byte[] SelectPreset(byte subFunction, byte preset, byte? bassMode) =>
        bassMode is { } mode
            ? Address(subFunction).Build(Operation.ParameterSet, preset, mode, 0x00)
            : Address(subFunction).Build(Operation.ParameterSet, preset, 0x00);

    public static byte[] SetBands(byte subFunction, byte preset, byte? bassMode, IReadOnlyList<int> rawBands)
    {
        var fields = new List<byte> { preset };
        if (bassMode is { } mode) fields.Add(mode);
        fields.Add((byte)rawBands.Count);
        fields.AddRange(rawBands.Select(v => (byte)Math.Clamp(v, 0, 255)));
        return Address(subFunction).Build(Operation.ParameterSet, fields.ToArray());
    }

    /// <summary>
    /// Reads a capability reply defensively. The band/step layout <c>[count, steps]</c> is confirmed for
    /// the custom-EQ sub-function; the preset list that may follow (count, then code and name per
    /// preset) is accepted only if every length adds up exactly.
    /// </summary>
    public static EqualizerCapability DecodeCapability(ProtocolMessage m)
    {
        var p = m.Payload;
        int? bands = p.Length > 2 && p[2] is > 0 and <= 16 ? p[2] : null;
        int? steps = p.Length > 3 && p[3] is > 1 and <= 64 ? p[3] : null;
        if (p.Length <= 4) return new EqualizerCapability(bands, steps, null);

        int count = p[4];
        int at = 5;
        var presets = new List<(byte, string?)>();
        for (int i = 0; i < count; i++)
        {
            if (at >= p.Length) return new EqualizerCapability(bands, steps, null);
            byte code = p[at++];
            if (!PayloadReader.TryReadPrefixedString(p, at, out var name, out at))
                return new EqualizerCapability(bands, steps, null);
            presets.Add((code, string.IsNullOrWhiteSpace(name) ? null : name));
        }
        return new EqualizerCapability(bands, steps, at == p.Length && presets.Count > 0 ? presets : null);
    }
}

/// <summary>
/// The custom equaliser with device-described bands (generation 2, EQ sub-function 0x31; confirmed
/// on a ULT FIELD 7). Capability reply: band count and step count. Extended reply 0x5B: one
/// (label type, 16-bit value) entry per band. Parameter: band count then one raw step per band.
/// </summary>
public static class CustomEqCodec
{
    public const byte SubFunction = 0x31;
    public static SettingAddress Address { get; } = new(ControlTable.Table1, EqualizerCodec.Group, SubFunction);

    public static (int Bands, int Steps)? DecodeCapability(ProtocolMessage m) =>
        Address.IsCapability(m) && m.HasBytes(4) && m[2] is > 0 and <= 16 ? (m[2], m[3] > 1 ? m[3] : 21) : null;

    public static string[]? DecodeBandLabels(ProtocolMessage m)
    {
        if (!Address.IsExtended(m) || !m.HasBytes(3)) return null;
        int n = m[2];
        var labels = new string[n];
        for (int i = 0; i < n; i++)
        {
            int at = 3 + 3 * i;
            if (at + 2 >= m.Length)
            {
                labels[i] = $"Band {i + 1}";
                continue;
            }
            byte kind = m[at];
            int value = (m[at + 1] << 8) | m[at + 2];
            labels[i] = kind switch
            {
                0x01 => value >= 1000 ? $"{value / 1000.0:0.#}k" : value.ToString(),
                0x02 => $"{value}k",
                0x10 when value == 0x0001 => "Clear Bass",
                _ => $"Band {i + 1}",
            };
        }
        return labels;
    }

    public static int[]? DecodeBands(ProtocolMessage m) =>
        Address.IsParameter(m) && m.HasBytes(3) ? m.Payload.Skip(3).Take(m[2]).Select(b => (int)b).ToArray() : null;

    public static byte[] SetBands(IReadOnlyList<int> rawSteps) =>
        Address.Build(Operation.ParameterSet, [(byte)rawSteps.Count, .. rawSteps.Select(s => (byte)Math.Clamp(s, 0, 255))]);
}
