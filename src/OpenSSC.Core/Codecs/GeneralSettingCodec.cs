using System.Globalization;
using OpenSSC.Core.Messages;

namespace OpenSSC.Core.Codecs;

public enum GeneralSettingKind : byte
{
    OnOff = 0x00,
    List = 0x01,
}

/// <summary>A device-described setting: the device supplies its own title and summary.</summary>
public sealed record GeneralSettingDescription(GeneralSettingKind Kind, string? Title, string? Summary);

/// <summary>
/// General settings (spec §4.9): up to four device-defined on/off or list settings, sub-functions
/// 0xD1 to 0xD4 of group 0xD0, in both generations. The capability reply carries the device's own
/// text describing each setting.
/// </summary>
public static class GeneralSettingCodec
{
    public const byte Group = MessageGroups.Gen2Table1.GeneralSettings;

    public static SettingAddress Address(byte subFunction) => new(ControlTable.Table1, Group, subFunction);

    /// <summary>
    /// <c>[id, sub, kind, (format), title, summary]</c> with length-prefixed texts. Whether a format
    /// byte precedes the title is not documented, so both positions are tried.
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
            return new GeneralSettingDescription(kind, Prettify(title), summary is null ? null : Prettify(summary));
        }
        return new GeneralSettingDescription(kind, null, null);
    }

    private static bool IsReadable(string text) =>
        text.Length > 1 && text.All(c => !char.IsControl(c));

    /// <summary>Some devices send identifiers such as "TOUCH_PANEL_SETTING"; show them as words.</summary>
    internal static string Prettify(string text)
    {
        if (!text.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_')) return text;
        var words = text.ToLowerInvariant().Replace('_', ' ').Trim();
        return words.Length == 0 ? text : char.ToUpper(words[0], CultureInfo.InvariantCulture) + words[1..];
    }
}
