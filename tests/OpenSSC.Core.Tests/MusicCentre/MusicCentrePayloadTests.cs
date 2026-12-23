using OpenSSC.Core.MusicCentre;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>The helpers both protocols read and write payloads with, and the names of sources.</summary>
public class MusicCentrePayloadTests
{
    // ------------------------------------------------------------------ PayloadCursor

    /// <summary>Reads one field, starting after a first byte, and says where the cursor then is.</summary>
    private static (object Value, int Position, int Remaining) Read(string field, string payload)
    {
        var cursor = new PayloadCursor(Wire.Bytes(payload), 1);
        object value = field switch
        {
            "Byte" => cursor.Byte(),
            "SByte" => cursor.SByte(),
            "UInt16" => cursor.UInt16(),
            "Int16" => cursor.Int16(),
            "Int32" => cursor.Int32(),
            "UInt32" => cursor.UInt32(),
            "Single" => cursor.Single(),
            "Text" => cursor.Text(),
            "Take" => Convert.ToHexString(cursor.Take(3)),
            _ => throw new ArgumentException(field),
        };
        return (value, cursor.Position, cursor.Remaining);
    }

    public static TheoryData<string, string, object, int> Fields => new()
    {
        { "Byte", "FF 80 01", (byte)0x80, 1 },
        { "SByte", "FF 80 01", (sbyte)-128, 1 },
        { "UInt16", "FF FFFE 01", (ushort)65534, 2 },
        { "Int16", "FF FFFE 01", (short)-2, 2 },
        { "Int32", "FF FFFFFF00 01", -256, 4 },
        { "UInt32", "FF FFFFFF00 01", 4294967040u, 4 },
        { "Single", "FF 3FC00000 01", 1.5f, 4 },
        { "Text", "FF 'Caf\u00e9' 01", "Caf\u00e9", 6 },
        { "Text", "FF '' 01", "", 1 },
        { "Text", "FF 05 4142 20 0000 01", "AB", 6 }, // padding at the end is dropped
        { "Text", "FF 02 FF41 01", "\uFFFDA", 3 },    // not UTF-8
        { "Take", "FF 010203 01", "010203", 3 },
    };

    [Theory]
    [MemberData(nameof(Fields))]
    public void AField_IsReadBigEndianAndPassed(string field, string payload, object value, int length) =>
        Assert.Equal((value, 1 + length, 1), Read(field, payload));

    [Theory]
    [InlineData("Byte", "FF")]
    [InlineData("SByte", "FF")]
    [InlineData("UInt16", "FF 01")]
    [InlineData("Int16", "FF 01")]
    [InlineData("Int32", "FF 010203")]
    [InlineData("UInt32", "FF 010203")]
    [InlineData("Single", "FF 010203")]
    [InlineData("Text", "FF")]
    [InlineData("Text", "FF 03 4142")]
    [InlineData("Take", "FF 0102")]
    [InlineData("Byte", "")] // the cursor starts past the end
    public void AFieldPastTheEnd_IsRefused(string field, string payload) =>
        Assert.Throws<MalformedMessageException>(() => Read(field, payload));

    // ------------------------------------------------------------------ PayloadText

    [Theory]
    [InlineData("HT", 255, "024854")]
    [InlineData("", 255, "00")]
    [InlineData("HT", 0, "00")]
    [InlineData("Caf\u00e9", 5, "05436166C3A9")]
    [InlineData("Caf\u00e9", 4, "03436166")]                   // two bytes, of which one would fit
    [InlineData("\u65e5\u672c\u8a9e", 8, "06E697A5E69CAC")]   // three bytes each
    [InlineData("a\U0001F600", 5, "0561F09F9880")]
    [InlineData("a\U0001F600", 4, "0161")]                     // a pair of UTF-16 characters goes as one
    [InlineData("\U0001F600", 3, "00")]
    public void AText_IsCutBetweenCharacters(string text, int maximum, string expected) =>
        Assert.Equal(expected, Convert.ToHexString(PayloadText.Prefixed(text, maximum)));

    [Fact]
    public void ALongText_IsCutToWhatItsLengthByteHolds()
    {
        byte[] bytes = PayloadText.Prefixed(new string('x', 300));
        Assert.Equal((256, 0xFF), (bytes.Length, bytes[0]));
    }

    [Theory]
    [InlineData(0, 0x00)]
    [InlineData(9, 0x09)]
    [InlineData(10, 0x10)]
    [InlineData(23, 0x23)]
    [InlineData(59, 0x59)]
    [InlineData(99, 0x99)]
    public void ANumber_BecomesTwoDigits(int value, byte expected) => Assert.Equal(expected, PayloadText.Bcd(value));

    [Theory]
    [InlineData("SOUND_FIELD", "Sound field")]
    [InlineData("soundField", "Sound field")]
    [InlineData("audio-delay.rear", "Audio delay rear")]
    [InlineData("_NIGHT__MODE_", "Night mode")]
    [InlineData("ClearAudio+", "Clear audio+")]
    [InlineData("EQ2", "Eq2")]
    [InlineData("Already A Name", "Already A Name")] // spaces: a text for people, not an identifier
    [InlineData("___", "")]
    [InlineData("", "")]
    public void AnIdentifier_BecomesReadable(string id, string expected) => Assert.Equal(expected, PayloadText.Humanise(id));

    // ------------------------------------------------------------------ SourceNames
    // Characterisation: only 0B, Bluetooth, is in the protocol notes. The other codes are the code's own.

    [Fact]
    public void TandemSources_HaveTheseNames()
    {
        string[] expected =
        [
            "01 Radio", "02 USB", "03 SensMe", "04 CD", "05 Audio in", "07 DAB radio", "08 SiriusXM", "09 HD Radio", "0B Bluetooth", "0C USB video",
            "0D iPod", "0E Walkman", "10 FM radio", "11 AM radio", "12 USB DAC", "13 Disc", "14 Game", "15 Satellite / cable", "16 Video", "17 TV",
            "18 HDMI", "19 Analogue", "1A Coaxial", "1B Optical", "1C AirPlay", "1D Source", "1E Home network", "1F Spotify", "20 Google Cast",
            "21 Music services", "22 USB-A", "23 Alexa", "24 S-Cast",
        ];
        Assert.Equal(expected, Enumerable.Range(0, 256).Where(c => SourceNames.Tandem((byte)c) is not null).Select(c => $"{c:X2} {SourceNames.Tandem((byte)c)}"));
    }

    [Theory]
    [InlineData(0x11, "Spotify")]
    [InlineData(0x12, "Google Cast")]
    [InlineData(0x13, "Alexa")]
    [InlineData(0x15, "Google Home")]
    [InlineData(0x16, "Home network")]
    [InlineData(0x17, "Bluetooth")]
    [InlineData(0x18, "Bluetooth LE Audio")]
    [InlineData(0x19, "Bluetooth LE Audio")]
    [InlineData(0xA0, "HDMI 1")]
    [InlineData(0xA3, "HDMI 4")]
    [InlineData(0xA4, "Source 0xA4")]
    [InlineData(0x00, "Source 0x00")]
    public void Mc1Sources_HaveTheseNames(byte function, string expected) => Assert.Equal(expected, SourceNames.Mc1(function));
}
