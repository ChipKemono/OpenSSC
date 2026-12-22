using System.Globalization;
using OpenSSC.Core.Messages;

namespace OpenSSC.Core.Codecs;

public enum GeneralSettingKind : byte
{
    OnOff = 0x00,
    List = 0x01,
}

/// <summary>
/// A device-described setting: the device supplies its own title and summary. Some devices send
/// identifiers such as "TOUCH_PANEL_SETTING" instead of text; <see cref="TitleKey"/> keeps the
/// identifier so the app can give well-known settings a proper name and explanation.
/// </summary>
public sealed record GeneralSettingDescription(GeneralSettingKind Kind, string? Title, string? Summary, string? TitleKey = null)
{
    /// <summary>True when the summary is only an identifier (such as "MULTIPOINT_SETTING_SUMMARY") rather than text.</summary>
    public bool SummaryIsKey { get; init; }
}

/// <summary>
/// General settings (spec §4.9): up to four device-defined on/off or list settings, sub-functions
/// 0xD1 to 0xD4 of group 0xD0, in both generations. The capability reply carries the device's own
/// text describing each setting.
/// </summary>
public static class GeneralSettingCodec
{
    public const byte Group = MessageGroups.Gen2Table1.GeneralSettings;

    public static SettingAddress Address(byte subFunction) => new(ControlTable.Table1, Group, subFunction);

    /// <summary>Decodes a capability reply in the layout of the given generation.</summary>
    public static GeneralSettingDescription? DecodeCapability(ProtocolMessage m, bool generation1) =>
        generation1 ? DecodeGen1Capability(m) : DecodeCapability(m);

    /// <summary>
    /// Generation 2: <c>[id, sub, kind, (format), title, summary]</c> with length-prefixed texts.
    /// Whether a format byte precedes the title is not documented, so both positions are tried.
    /// </summary>
    public static GeneralSettingDescription? DecodeCapability(ProtocolMessage m)
    {
        if (!m.HasBytes(3)) return null;
        var kind = m[2] == 0x01 ? GeneralSettingKind.List : GeneralSettingKind.OnOff;
        foreach (int start in new[] { 4, 3 })
        {
            if (!PayloadReader.TryReadPrefixedString(m.Payload, start, out var title, out int next) || !IsReadable(title))
                continue;
            string? summary = PayloadReader.TryReadPrefixedString(m.Payload, next, out var s, out _) && IsReadable(s) ? s : null;
            return Describe(kind, title, summary);
        }
        return new GeneralSettingDescription(kind, null, null);
    }

    /// <summary>
    /// Generation 1 (public WH-1000XM4 traffic and protocol headers): <c>[id, sub, format, title,
    /// summary, kind]</c>, where format 0x01 is plain text and 0x02 an identifier, the texts are
    /// length-prefixed, and kind 0x01 is on/off and 0x02 a list.
    /// </summary>
    public static GeneralSettingDescription? DecodeGen1Capability(ProtocolMessage m)
    {
        if (!m.HasBytes(4)) return null;
        if (!PayloadReader.TryReadPrefixedString(m.Payload, 3, out var title, out int next) || !IsReadable(title))
            return DecodeCapability(m); // not the documented layout: fall back to the generation-2 reading
        string? summary = null;
        if (PayloadReader.TryReadPrefixedString(m.Payload, next, out var s, out int after))
        {
            summary = IsReadable(s) ? s : null;
            next = after;
        }
        var kind = m.ByteAt(next) == 0x02 ? GeneralSettingKind.List : GeneralSettingKind.OnOff;
        return Describe(kind, title, summary);
    }

    private static GeneralSettingDescription Describe(GeneralSettingKind kind, string title, string? summary) =>
        new(kind, Prettify(title), summary is null || IsIdentifier(summary) ? null : summary, IsIdentifier(title) ? title : null)
        {
            SummaryIsKey = summary is not null && IsIdentifier(summary),
        };

    private static bool IsReadable(string text) =>
        text.Length > 1 && text.All(c => !char.IsControl(c));

    private static bool IsIdentifier(string text) =>
        text.Length > 0 && text.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_');

    /// <summary>Some devices send identifiers such as "TOUCH_PANEL_SETTING"; show them as words.</summary>
    internal static string Prettify(string text)
    {
        if (!IsIdentifier(text)) return text;
        var words = text.ToLowerInvariant().Replace('_', ' ').Trim();
        return words.Length == 0 ? text : char.ToUpper(words[0], CultureInfo.InvariantCulture) + words[1..];
    }
}
