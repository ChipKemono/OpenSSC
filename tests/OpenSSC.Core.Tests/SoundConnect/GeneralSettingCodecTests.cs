using OpenSSC.Core.Codecs;
using static OpenSSC.Core.Tests.SoundConnect.Wire;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>Settings a device describes itself, A29 (spec §4.9 "General settings").</summary>
public class GeneralSettingCodecTests
{
    private const string Touch = "05 546F756368";       // "Touch"
    private const string TapIt = "06 54617020697 4";     // "Tap it"
    private const string TouchKey = "0B 544F5543485F50414E454C"; // "TOUCH_PANEL"
    private const string SummaryKey = "05 535F4B4559";  // "S_KEY"

    /// <summary>Characterisation: records what the code reads today, not confirmed by a source. The spec gives no layout for the capability reply.</summary>
    [Theory]
    // Generation 2: kind at 2 (00 on/off, 01 list), then the texts, with or without a format byte before them.
    [InlineData(false, "D1D1 00 00" + Touch + TapIt, "OnOff | Touch | Tap it | - | False")]
    [InlineData(false, "D1D1 01 00" + Touch + TapIt, "List | Touch | Tap it | - | False")]
    [InlineData(false, "D1D2 00" + Touch + TapIt, "OnOff | Touch | Tap it | - | False")]
    [InlineData(false, "D1D2 01" + Touch, "List | Touch | - | - | False")]
    [InlineData(false, "D1D1 00 00" + TouchKey + SummaryKey, "OnOff | Touch panel | - | TOUCH_PANEL | True")]
    [InlineData(false, "D1D1 00", "OnOff | - | - | - | False")]
    // Generation 1: format at 2 (01 text, 02 identifier), the texts, then the kind (01 on/off, 02 list).
    [InlineData(true, "D1D1 01" + Touch + TapIt + "01", "OnOff | Touch | Tap it | - | False")]
    [InlineData(true, "D1D1 01" + Touch + TapIt + "02", "List | Touch | Tap it | - | False")]
    [InlineData(true, "D1D1 02" + TouchKey + SummaryKey + "01", "OnOff | Touch panel | - | TOUCH_PANEL | True")]
    [InlineData(true, "D1D1 02" + TouchKey + "00" + "02", "List | Touch panel | - | TOUCH_PANEL | False")]
    [InlineData(true, "D1D1 01" + Touch, "OnOff | Touch | - | - | False")]
    public void Capability(bool generation1, string hex, string expected)
    {
        var d = GeneralSettingCodec.DecodeCapability(T1(hex), generation1)!;
        Assert.Equal(expected, $"{d.Kind} | {d.Title ?? "-"} | {d.Summary ?? "-"} | {d.TitleKey ?? "-"} | {d.SummaryIsKey}");
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 4)]
    public void Capability_CutShortNeverInventsText(bool generation1, int shortest)
    {
        string layout = generation1 ? "D1D1 01" + Touch + TapIt + "01" : "D1D1 00 00" + Touch + TapIt;
        foreach (var message in Truncations(T1(layout)))
        {
            var description = GeneralSettingCodec.DecodeCapability(message, generation1);
            Assert.Equal(message.Length < shortest, description is null);
            Assert.True(description?.Title is null or "Touch", $"{message}: {description?.Title}");
            Assert.True(description?.Summary is null or "Tap it", $"{message}: {description?.Summary}");
        }
    }

    [Theory]
    [InlineData("TOUCH_PANEL_SETTING", "Touch panel setting")]
    [InlineData("MODE2", "Mode2")]
    [InlineData("Touch panel", "Touch panel")] // text, not an identifier
    [InlineData("_", "_")]
    public void Identifiers_BecomeWords(string text, string expected) => Assert.Equal(expected, GeneralSettingCodec.Prettify(text));
}
