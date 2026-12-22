using System.Globalization;
using OpenSSC.Core.MusicCentre;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Characterisation: records how the code reads a status today, not confirmed by a source. The
/// protocol notes give a status as "text type, name, available, question first, …, the range or the
/// choices"; the bytes in between, and what a text type means, are only in the code.
/// </summary>
public class Mc1CharacterisationTests
{
    private static string Labels(DeviceControl control) => string.Join(",", control.Options.Select(o => o.Label));

    [Theory]
    [InlineData("00 'BASS_BOOST'", "Bass boost")] // the ID of a text
    [InlineData("01 'BASS_BOOST'", "BASS_BOOST")] // the text itself
    [InlineData("01 ''", "From the tree")]
    public async Task AName_IsATextOrATextsId(string name, string expected)
    {
        await using var rig = await Mc1SettingsTests.WithSetting("b", "32", name + "00 00").ReadyAsync();
        Assert.Equal([$"Sound / {expected}"], rig.Listing);
    }

    /// <summary>One byte, minimum, maximum, interval.</summary>
    [Theory]
    [InlineData("00 FFFFFFF6 0000000A 02", "-10..10 step 2")]
    [InlineData("FF 00000000 000003E8 0A", "0..1000 step 10")]
    [InlineData("00 00000000 00000005 00", "0..5 step 1")]
    public async Task AnIntegerRange_HasAnInterval(string rest, string expected)
    {
        await using var rig = await Mc1SettingsTests.WithSetting("ri", "36", "01 'Setting' 00 00" + rest).ReadyAsync();
        var control = rig.Control("Setting");
        Assert.Equal(expected, Wire.Range(control.Minimum, control.Maximum, control.Step));
    }

    /// <summary>One byte, minimum, maximum. What follows isn't read; steps are always 0.1.</summary>
    [Theory]
    [InlineData("00 BF800000 3F800000", "-1..1 step 0.1")]
    [InlineData("00 3DCCCCCD 42C80000 3F000000", "0.1..100 step 0.1")]
    public async Task AFloatRange_GoesInTenths(string rest, string expected)
    {
        await using var rig = await Mc1SettingsTests.WithSetting("rf", "37", "01 'Setting' 00 00" + rest).ReadyAsync();
        var control = rig.Control("Setting");
        Assert.Equal((expected, 1), (Wire.Range(control.Minimum, control.Maximum, control.Step), control.Decimals));
    }

    /// <summary>For each choice: 00 for available, two bytes for questions before and after, and the choice.</summary>
    [Fact]
    public async Task Choices_HaveThreeBytesBeforeThem()
    {
        await using (var rig = await Mc1SettingsTests.WithSetting("es", "33", "01 'Setting' 00 00 03 000000 00 'LIVE_HALL' 010000 01 'Party' 000101 01 'Off'").ReadyAsync())
        {
            Assert.Equal("Live hall,Party,Off", Labels(rig.Control("Setting")));
            Assert.Equal([1], rig.State("Setting").DisabledOptions);
        }
        await using (var rig = await Mc1SettingsTests.WithSetting("ei", "34", "01 'Setting' 00 00 02 000000 0000001E 000000 0000003C").ReadyAsync())
            Assert.Equal("30,60", Labels(rig.Control("Setting")));
        await using (var rig = await Mc1SettingsTests.WithSetting("ef", "35", "01 'Setting' 00 00 02 000000 3DCCCCCD 000000 40000000").ReadyAsync())
            Assert.Equal($"{0.1.ToString(CultureInfo.CurrentCulture)},2", Labels(rig.Control("Setting")));
    }

    [Theory]
    [InlineData("es", "33", "00")]
    [InlineData("ri", "36", "00 00000005 00000005 01")]
    [InlineData("ri", "36", "00 00000005 00000001 01")]
    [InlineData("rf", "37", "00 3F800000 3F800000")]
    public async Task ASettingWithNothingToChoose_IsLeftOut(string type, string function, string rest)
    {
        await using var rig = await Mc1SettingsTests.WithSetting(type, function, "01 'Setting' 00 00" + rest).ReadyAsync();
        Assert.Empty(rig.Session.Controls);
    }

    /// <summary>In a text's value the type 0 is an ID too.</summary>
    [Fact]
    public async Task ATextValue_CanBeATextsId()
    {
        await using var rig = await Mc1SettingsTests.WithSetting("s", "31", "01 'Name' 00 00 00 00 20").ReadyAsync();
        await rig.ReceiveAsync("37 31 0012 00 'LIVING_ROOM'");
        Assert.Equal("Living room", rig.State("Name").Text);
    }

    [Fact]
    public async Task TheVersion_IsTheFirstByteAndTheRestInDecimal()
    {
        await using var rig = await Rig.Mc1("").ReadyAsync();
        Assert.Equal("Music Centre (MC1), version 2.1024", rig.Session.ProtocolDescription);
    }
}
