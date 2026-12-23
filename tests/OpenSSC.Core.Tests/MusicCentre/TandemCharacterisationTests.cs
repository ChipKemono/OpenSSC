using OpenSSC.Core.MusicCentre;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Characterisation: records what the code sends and shows today, not confirmed by a source. The
/// protocol notes name these editors and messages, but not the bytes or meanings tested here.
/// </summary>
public class TandemCharacterisationTests
{
    /// <summary>The notes give lists value type 00; this one is written with its own.</summary>
    [Fact]
    public Task AListWithACaution_IsSetWithValueType22() =>
        TandemExchange.RunAsync("22 00 02 00 0101 'A' 00 0102 'B'", ControlKind.Choice, "0..0 step 1", ("0101", "22 00"), 0x0101, 0x0102, ("0102", "2200"));

    [Theory]
    [InlineData(1, "050100")]
    [InlineData(-1, "050101")]
    public Task AnUpDownSetting_SendsZeroForUp(double write, string set) =>
        TandemExchange.RunAsync("05 02 F6 0A 00", ControlKind.Stepper, "-10..10 step 1", ("0007", "05 01 03"), null, write, ("0007", set));

    [Theory]
    [InlineData("12 01 00", 0, 2, "120102")]
    [InlineData("12 01 02", 2, 1, "120101")]
    public Task HighMediumLow_IsZeroOneTwo(string reply, double value, double write, string set) =>
        TandemExchange.RunAsync("12 00 00", ControlKind.Choice, "0..0 step 1", ("0007", reply), value, write, ("0007", set));

    [Fact]
    public async Task HighMediumLow_IsShownInThatOrder()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 02 FFFF 12 00 00");
        Assert.Equal([(0, "High"), (1, "Medium"), (2, "Low")], rig.Session.Controls[0].Options.Select(o => (o.Id, o.Label)));
    }

    [Fact]
    public Task AJogDial_IsSetWithASecondByte() =>
        TandemExchange.RunAsync("32 03 F6 0A 02 00", ControlKind.Number, "-10..10 step 2", ("0007", "32 02 FC 01"), -4, 6, ("0007", "32020601"));

    [Theory]
    [InlineData("06 20 05 01 FFFF 01 0007 'Reset'", "06 20 05 02 0007 20 00 00", "932005000720" + "0100")]
    [InlineData("0C 10 01 FFFF 01 0007 'Reset'", "0C 10 02 0007 20 00 00", "F410000720" + "0100")]
    public async Task AnAction_IsConfirmedAndRunWithoutReadingItBack(string menu, string element, string set)
    {
        await using var rig = await Rig.ReadyTandemAsync(menu, element);
        var control = rig.Control("Reset");
        Assert.Equal((ControlKind.Action, true), (control.Kind, control.NeedsConfirmation));
        Assert.True(rig.State("Reset").IsEnabled);
        await rig.RefreshAsync();
        Assert.Empty(rig.TakeSent());
        Assert.True(await rig.WriteAsync("Reset", 0));
        Assert.Equal([set], rig.TakeSent());

        // A change to it has nothing to read either.
        await rig.ReceiveAsync(set.StartsWith("F4", StringComparison.Ordinal) ? "F5 10 01 0007 01" : "94 20 05 01 0007 01");
        Assert.False(rig.State("Reset").IsEnabled);
        Assert.Empty(rig.TakeSent());
    }

    [Theory]
    [InlineData("00", null)]
    [InlineData("01", "Hz")]
    [InlineData("02", "kHz")]
    [InlineData("03", "MHz")]
    [InlineData("04", null)]
    public async Task ANumbersUnit_IsAFrequency(string code, string? unit)
    {
        await using var rig = await Rig.ReadyTandemAsync($"06 12 02 FFFF 02 08 0000 0064 0001 00 {code} 00");
        Assert.Equal(unit, rig.Session.Controls[0].Unit);
    }

    [Theory]
    [InlineData("0000 0064", "0..100 step 1")]
    [InlineData("0000 0064 0005", "0..100 step 5")]
    [InlineData("0000 0064 0000", "0..100 step 1")]
    [InlineData("0000 0064 0005 01", "0..10 step 0.5")]
    public async Task ANumberWithAShortDetail_UsesWhatIsThere(string detail, string range)
    {
        int length = Wire.Bytes(detail).Length;
        await using var rig = await Rig.ReadyTandemAsync($"06 12 02 FFFF 02 {length:X2} {detail} 00");
        var control = rig.Session.Controls[0];
        Assert.Equal(range, Wire.Range(control.Minimum, control.Maximum, control.Step));
    }

    /// <summary>06 00 lists sound categories. A sound mode it says nothing more about is a plain switch.</summary>
    [Fact]
    public async Task ASoundModeThatIsOnlyMentioned_IsASwitch()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 00 02 1000 1100");
        Assert.Equal(["Sound mode / Sound mode"], rig.Listing);
        rig.On("9111FFFF00", "92 11 FFFF 00 00 00 01 01 01");
        Assert.True(await rig.WriteAsync("Sound mode", 1));
        Assert.Equal(["9311FFFF010101", "9111FFFF00"], rig.TakeSent());
        Assert.Equal(1, rig.State("Sound mode").Value);
    }

    [Fact]
    public async Task ASoundModeWithADescription_IsNotReplaced()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 00 01 1100", "06 11 00 'Mode'", "06 11 02 FFFF 00 00 01 00 0101 'A'");
        Assert.Equal(["Mode / Mode"], rig.Listing);
        Assert.Equal(ControlKind.Choice, rig.Control("Mode").Kind);
    }

    [Theory]
    [InlineData("06 10", "Equaliser")]
    [InlineData("06 11", "Sound mode")]
    [InlineData("06 12", "Sound field")]
    [InlineData("06 20 01", "Sound settings")]
    [InlineData("0C 10", "Speaker set-up")]
    [InlineData("0C 11", "Display")]
    [InlineData("0C 12", "Power")]
    [InlineData("0C 13", "Clock and timer")]
    [InlineData("0C 20 01", "System settings")]
    [InlineData("0C 31", "System settings")]
    [InlineData("0C 33", "Lighting")]
    public async Task AMenuWithoutAName_GetsOne(string type, string name)
    {
        await using var rig = await Rig.ReadyTandemAsync(type + "02 FFFF 01 00 00");
        Assert.Equal([$"{name} / {name}"], rig.Listing);
    }

    [Fact]
    public async Task SeveralMenusWithoutANameAreNumbered()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 20 01 02 FFFF 01 00 00", "06 20 04 02 FFFF 01 00 00");
        Assert.Equal(["Sound settings 1 / Sound settings 1", "Sound settings 4 / Sound settings 4"], rig.Listing);
    }

    /// <summary>A curve for an equaliser whose preset isn't known goes to the equaliser itself.</summary>
    [Fact]
    public async Task ACurveBeforeAnyReply_IsWrittenToTheTopItem()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 10 02 FFFF 10 02 02 0B 00");
        rig.On("9110FFFF01", "92 10 FFFF 00 00 00 10 04 0106 0207");
        Assert.True(await rig.WriteAsync("Equaliser", new ControlWrite { Bands = new Dictionary<int, int> { [1] = 0, [2] = 1 } }));
        Assert.Equal(["9310FFFF100401060207", "9110FFFF01"], rig.TakeSent());
    }

    [Theory]
    [InlineData("0B", "-5..5 step 1")]
    [InlineData("0A", "-4..5 step 1")]
    [InlineData("02", "0..1 step 1")]
    public async Task AnEqualisersLevels_AreCentredOnZero(string levels, string range)
    {
        await using var rig = await Rig.ReadyTandemAsync($"06 10 02 FFFF 10 02 05 {levels} 00");
        var control = rig.Session.Controls[0];
        Assert.Equal(range, Wire.Range(control.Minimum, control.Maximum, control.Step));
        Assert.Equal(["Band 1", "Band 2", "Band 3", "Band 4", "Band 5"], control.Bands.Select(b => b.Label));
    }

    /// <summary>
    /// The host still ends the description that was broken off (0F 00) before it starts again. The
    /// notes only say that it repeats the steps.
    /// </summary>
    [Fact]
    public async Task StartingOverHalfway_SendsAnEndForBothDescriptions()
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        rig.On("0F02");
        var ready = rig.InitializeAsync();
        await rig.WaitingAsync("0F02", 30);
        rig.On("0F02", "06 01 01 33", "03");
        rig.Send(Rig.Introduction);
        await ready;
        Assert.Equal(["0F01", "01134507", "05000001", "0F02", "0F00", "0F01", "01134507", "05000001", "0F02", "0F00"], rig.Sent);
    }

    [Theory]
    [InlineData("00 5010 40 00", "Music Centre (Tandem), version 5.010")]
    [InlineData("00 4000 40 00", "Music Centre (Tandem), version 4.000")]
    public async Task TheVersion_IsShownWithAPoint(string introduction, string expected)
    {
        await using var rig = await Rig.Tandem(introduction, "06 01 01 33").ReadyAsync();
        Assert.Equal(expected, rig.Session.ProtocolDescription);
    }
}
