using OpenSSC.Core.MusicCentre;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// The settings a Tandem device describes: T4 and T7 to T10 of docs/audit/PROTOCOLS.md. Layouts are
/// from "Description messages" and "Values" in docs/MUSIC-CENTRE-PROTOCOL.md.
/// </summary>
public class TandemSettingsTests
{
    private const string TwoChoices = "00 02 00 0101 'A' 00 0102 'B'";

    // ------------------------------------------------------------------ the tree

    public static TheoryData<string, string[], string[]> Trees => new()
    {
        { "class 00 names the menu", ["06 12 00 'Surround'", "06 12 02 FFFF 01 00 00"], ["Surround / Surround"] },
        { "class 20 with a text", ["06 12 20 00 'Klang_Feld' 05", "06 12 22 FFFF 01 00 00"], ["Klang_Feld / Klang_Feld"] },
        { "class 20 with a text's ID", ["06 12 20 01 'SOUND_EFFECT' 05", "06 12 22 FFFF 01 00 00"], ["Sound effect / Sound effect"] },
        {
            "class 01 lists what is in a menu",
            ["0C 20 03 00 'Timers'", "0C 20 03 01 FFFF 02 0001 'Sleep' 0002 'Wake'", "0C 20 03 02 0002 01 00 00", "0C 20 03 02 0001 01 00 00"],
            ["Timers / Sleep", "Timers / Wake"]
        },
        {
            "class 21 has a name type and a description code",
            ["0C 11 00 'Screen'", "0C 11 21 FFFF 02 0001 01 'LED_LIGHT' 07 0002 00 'Dimmer' 00", "0C 11 22 0001 01 00 00", "0C 11 22 0002 01 00 00"],
            ["Screen / Led light", "Screen / Dimmer"]
        },
        {
            "a menu within a menu keeps its name",
            ["0C 10 00 'Speakers'", "0C 10 01 FFFF 01 0001 'Subwoofer'", "0C 10 01 0001 02 0002 'Level' 0003 'Phase'", "0C 10 02 0002 01 00 00", "0C 10 02 0003 01 00 00"],
            ["Speakers / Subwoofer · Level", "Speakers / Subwoofer · Phase"]
        },
        {
            "three levels",
            ["0C 10 00 'Speakers'", "0C 10 01 FFFF 01 0001 'Rear'", "0C 10 01 0001 01 0002 'Left'", "0C 10 01 0002 01 0003 'Level'", "0C 10 02 0003 01 00 00"],
            ["Speakers / Rear · Left · Level"]
        },
        {
            "a menu can be a setting too",
            ["0C 10 00 'Speakers'", "0C 10 01 FFFF 01 0001 'Rear'", "0C 10 01 0001 01 0002 'Level'", "0C 10 02 0001 01 00 00", "0C 10 02 0002 01 00 00"],
            ["Speakers / Rear", "Speakers / Rear · Level"]
        },
        {
            "an item below itself",
            ["0C 10 00 'Loop'", "0C 10 01 FFFF 01 0001 'One'", "0C 10 01 0001 01 0001 'Again'", "0C 10 02 0001 01 00 00"],
            ["Loop / One"]
        },
        {
            "two items below each other",
            ["0C 10 00 'Loop'", "0C 10 01 FFFF 01 0001 'One'", "0C 10 01 0001 01 0002 'Two'", "0C 10 01 0002 01 0001 'Again'", "0C 10 02 0001 01 00 00", "0C 10 02 0002 01 00 00"],
            ["Loop / One", "Loop / One · Two"]
        },
        {
            "the top item below another",
            ["0C 10 00 'Loop'", "0C 10 01 FFFF 01 0001 'One'", "0C 10 01 0001 01 FFFF 'Top'", "0C 10 02 0001 01 00 00"],
            ["Loop / One"]
        },
        {
            "the same item in the plain and the extended form",
            ["0C 10 00 'Speakers'", "0C 10 01 FFFF 01 0001 'Old'", "0C 10 21 FFFF 01 0001 00 'New' 00", "0C 10 02 0001 01 00 00"],
            ["Speakers / New"]
        },
        {
            "a menu that comes in several messages",
            ["0C 10 00 'Speakers'", "0C 10 01 FFFF 01 0002 'First'", "0C 10 01 FFFF 01 0001 'Second'", "0C 10 02 0001 01 00 00", "0C 10 02 0002 01 00 00"],
            ["Speakers / First", "Speakers / Second"]
        },
        {
            "every control number is a menu of its own",
            ["06 20 02 00 'Voice'", "06 20 02 02 FFFF 01 00 00", "06 20 01 00 'Night'", "06 20 01 02 FFFF 01 00 00"],
            ["Night / Night", "Voice / Voice"]
        },
        {
            "sound comes before system",
            ["0C 33 00 'Light'", "0C 33 02 FFFF 01 00 00", "06 12 00 'Field'", "06 12 02 FFFF 01 00 00"],
            ["Field / Field", "Light / Light"]
        },
        { "an item no menu lists", ["0C 10 00 'Speakers'", "0C 10 02 0001 01 00 00"], [] },
        { "an item without a description", ["0C 10 00 'Speakers'", "0C 10 01 FFFF 01 0001 'One'"], [] },
        { "a class and a type OpenSSC doesn't know", ["0C 10 05 0001", "0C 40 02 FFFF 01 00 00", "06 30 02 FFFF 01 00 00"], [] },
    };

    [Theory]
    [MemberData(nameof(Trees))]
    public async Task ATree_BecomesTheseControls(string tree, string[] description, string[] expected)
    {
        await using var rig = await Rig.ReadyTandemAsync(description);
        Assert.True(expected.SequenceEqual(rig.Listing), $"{tree}: {string.Join(", ", rig.Listing)}");
    }

    [Theory]
    [InlineData("06 10", ControlArea.Sound)]
    [InlineData("06 11", ControlArea.Sound)]
    [InlineData("06 12", ControlArea.Sound)]
    [InlineData("06 20 01", ControlArea.Sound)]
    [InlineData("0C 10", ControlArea.Sound)]
    [InlineData("0C 11", ControlArea.System)]
    [InlineData("0C 12", ControlArea.Power)]
    [InlineData("0C 13", ControlArea.System)]
    [InlineData("0C 20 01", ControlArea.System)]
    [InlineData("0C 31", ControlArea.System)]
    [InlineData("0C 33", ControlArea.Lighting)]
    public async Task EveryTypeOfSetting_HasItsArea(string type, ControlArea area)
    {
        await using var rig = await Rig.ReadyTandemAsync(type + "00 'Menu'", type + "02 FFFF 01 00 00");
        Assert.Equal(area, rig.Control("Menu").Area);
    }

    [Theory]
    [InlineData("02", "", "")]
    [InlineData("22", "00", "00")] // the extended form: a name type before each text, a description code after it
    public async Task ALongList_IsPutTogetherFromItsParts(string kind, string before, string after)
    {
        await using var rig = await Rig.ReadyTandemAsync(
            "06 12 00 'Field'",
            $"06 12 {kind} FFFF 00 00 02 00 0101 {before} 'A' {after} 00 0102 {before} 'B' {after}",
            $"06 12 {kind} FFFF 00 00 02 00 0103 {before} 'C' {after} 00 0104 {before} 'D' {after}",
            $"06 12 {kind} FFFF 00 00 01 00 0105 {before} 'E' {after}");
        Assert.Equal([(0x0101, "A"), (0x0102, "B"), (0x0103, "C"), (0x0104, "D"), (0x0105, "E")],
            rig.Control("Field").Options.Select(o => (o.Id, o.Label)));
    }

    [Fact]
    public async Task ADescriptionWithAnotherSelectType_ReplacesTheEarlierOne()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 00 'Field'", "06 12 02 FFFF 00" + TwoChoices, "06 12 02 FFFF 06 00 01 00 0103 'C'");
        Assert.Equal(["C"], rig.Control("Field").Options.Select(o => o.Label));
    }

    // ------------------------------------------------------------------ editors

    [Theory]
    [InlineData("00", false)]
    [InlineData("06", false)]
    [InlineData("07", false)]
    [InlineData("08", true)]  // Sony's app shows a dialogue for these two
    [InlineData("22", true)]
    public async Task AList_HasItsChoices(string selectType, bool asksFirst)
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 00 'Field'", $"06 12 02 FFFF {selectType}" + TwoChoices);
        var control = rig.Control("Field");
        Assert.Equal((ControlKind.Choice, asksFirst), (control.Kind, control.NeedsConfirmation));
        Assert.Equal([(0x0101, "A"), (0x0102, "B")], control.Options.Select(o => (o.Id, o.Label)));
    }

    /// <summary>In a set or a reply the item of a list is the choice, with value type 00 and no value.</summary>
    [Theory]
    [InlineData("00")]
    [InlineData("06")]
    [InlineData("07")]
    [InlineData("08")]
    public Task AList_IsAddressedByItsChoice(string selectType) =>
        TandemExchange.RunAsync(selectType + TwoChoices, ControlKind.Choice, "0..0 step 1", ("0101", "00 00"), 0x0101, 0x0102, ("0102", "0000"));

    [Theory]
    [InlineData("01 01 00", 0, 1, "010101")]
    [InlineData("01 01 01", 1, 0, "010100")]
    public Task AnOnOffSetting_IsOneByte(string reply, double value, double write, string set) =>
        TandemExchange.RunAsync("01 00 00", ControlKind.Toggle, "0..0 step 1", ("0007", reply), value, write, ("0007", set));

    /// <summary>Detail: minimum, maximum and interval of two bytes each, decimals, unit.</summary>
    [Theory]
    [InlineData("0000 012C 0019 00 00", "0..300 step 25", "02 02 0032", 50, 75, "0202004B")]
    [InlineData("FFF6 000A 0002 01 00", "-1..1 step 0.2", "02 02 0004", 0.4, -0.6, "0202FFFA")]
    [InlineData("D8F0 2710 0001 02 00", "-100..100 step 0.01", "02 02 D8F0", -100, 99.99, "0202270F")]
    public Task ANumber_IsTwoBytesWithItsDecimals(string detail, string range, string reply, double value, double write, string set) =>
        TandemExchange.RunAsync($"02 08 {detail} 00", ControlKind.Number, range, ("0007", reply), value, write, ("0007", set));

    /// <summary>Detail: signed minimum and maximum, interval.</summary>
    [Theory]
    [InlineData("03", "F6 0A 02", "-10..10 step 2", "03 01 FC", -4, 6, "030106")]
    [InlineData("03", "00 32 01", "0..50 step 1", "03 01 0C", 12, 50, "030132")]
    [InlineData("04", "F6 0A 01", "-10..10 step 1", "04 01 07", 7, -10, "0401F6")]
    [InlineData("04", "80 7F 05", "-128..127 step 5", "04 01 80", -128, 127, "04017F")]
    public Task ASlider_IsOneSignedByte(string selectType, string detail, string range, string reply, double value, double write, string set) =>
        TandemExchange.RunAsync($"{selectType} 03 {detail} 00", ControlKind.Number, range, ("0007", reply), value, write, ("0007", set));

    [Theory]
    [InlineData("21")]
    [InlineData("31")]
    public async Task AText_IsShownAndCannotBeWritten(string selectType)
    {
        await using var rig = await Rig.ReadyTandemAsync("0C 31 00 'Address'", $"0C 31 02 FFFF {selectType} 00 00");
        Assert.Equal(ControlKind.Label, rig.Control("Address").Kind);
        rig.On("F231FFFF", $"F3 31 FFFF 00 00 {selectType} '10.0.0.7'");
        await rig.RefreshAsync();
        Assert.Equal("10.0.0.7", rig.State("Address").Text);

        rig.TakeSent();
        Assert.False(await rig.WriteAsync("Address", new ControlWrite { Text = "10.0.0.8" }));
        Assert.Empty(rig.TakeSent());
    }

    [Theory]
    [InlineData("a list without choices", "00 00 00")]
    [InlineData("a number whose maximum is its minimum", "02 04 0064 0064 00")]
    [InlineData("a number without a range", "02 00 00")]
    [InlineData("a slider whose maximum is below its minimum", "03 03 0A F6 01 00")]
    [InlineData("a slider without a range", "04 00 00")]
    [InlineData("an equaliser without bands", "10 02 00 0B 00")]
    [InlineData("an equaliser with one level", "10 02 05 01 00")]
    [InlineData("an equaliser without detail", "10 00 00")]
    [InlineData("an unknown select type", "40 00 00")]
    public async Task ASettingThatCannotBeEdited_IsLeftOut(string what, string element)
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 00 'Field'", "06 12 02 FFFF" + element, "0C 33 02 FFFF 01 00 00");
        Assert.True(rig.Listing.Length == 1, what);
        await rig.RefreshAsync();
        Assert.Equal(["F233FFFF"], rig.TakeSent());
    }

    // ------------------------------------------------------------------ the equaliser

    private const string FiveBands = "06 10 02 FFFF 10 02 05 0B 02 00 0201 'Flat' 00 0202 'Rock'";

    /// <summary>
    /// Asking with option 01 adds the bands' frequencies. Levels count from 1, so of 11 levels 6 is the middle.
    /// </summary>
    [Fact]
    public async Task TheEqualiser_HasPresetsBandsAndLevels()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 10 00 'Equaliser'", FiveBands);
        rig.On("9110FFFF01", "92 10 0202 01 05 01 0064 02 014A 03 03E8 04 0BB8 05 2710 00 00 10 0A 01 04 02 06 03 08 04 01 05 0B");
        await rig.RefreshAsync();

        var control = rig.Control("Equaliser");
        Assert.Equal((ControlKind.Equaliser, "-5..5 step 1"), (control.Kind, Wire.Range(control.Minimum, control.Maximum, control.Step)));
        Assert.Equal([(0x0201, "Flat"), (0x0202, "Rock")], control.Options.Select(o => (o.Id, o.Label)));
        Assert.Equal([(1, "100"), (2, "330"), (3, "1k"), (4, "3k"), (5, "10k")], control.Bands.Select(b => (b.Id, b.Label)));
        Assert.Equal(0x0202, rig.State("Equaliser").Value);
        Assert.Equal([(1, -2), (2, 0), (3, 2), (4, -5), (5, 5)], rig.State("Equaliser").Bands.OrderBy(b => b.Key).Select(b => (b.Key, b.Value)));

        rig.TakeSent();
        Assert.True(await rig.WriteAsync("Equaliser", 0x0201));
        Assert.Equal(["931002010000", "9110FFFF01"], rig.TakeSent());

        // A curve goes to the preset in use, every band at once. Levels outside the range are cut to it.
        var curve = new Dictionary<int, int> { [2] = 0, [1] = 5, [3] = -5, [4] = 99, [5] = -99 };
        Assert.True(await rig.WriteAsync("Equaliser", new ControlWrite { Bands = curve }));
        Assert.Equal(["93100202100A010B02060301040B0501", "9110FFFF01"], rig.TakeSent());
    }

    [Fact]
    public async Task OneBand_CanChangeByItself()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 10 00 'Equaliser'", FiveBands);
        await rig.ReceiveAsync("92 10 0201 00 00 00 10 04 01 06 02 06");
        await rig.ReceiveAsync("92 10 0201 00 00 00 11 02 02 08");
        Assert.Equal([(1, 0), (2, 2)], rig.State("Equaliser").Bands.OrderBy(b => b.Key).Select(b => (b.Key, b.Value)));
    }

    // ------------------------------------------------------------------ changes on the device

    private static readonly string[] TwoSettings =
        ["0C 10 00 'Speakers'", "0C 10 01 FFFF 02 0001 'First' 0002 'Second'", "0C 10 02 0001 01 00 00", "0C 10 02 0002 01 00 00"];

    /// <summary>Enable is 00 when the setting can be used.</summary>
    [Theory]
    [InlineData("00", true)]
    [InlineData("01", false)]
    public async Task AReply_SaysWhetherTheSettingCanBeUsed(string enable, bool enabled)
    {
        await using var rig = await Rig.ReadyTandemAsync(TwoSettings);
        await rig.ReceiveAsync($"F3 10 0001 00 {enable} 01 01 01");
        Assert.Equal((1, enabled), (rig.State("First").Value, rig.State("First").IsEnabled));
    }

    /// <summary>"Changed" names settings without their values, so each is read again.</summary>
    [Fact]
    public async Task ChangedSettings_AreReadAgain()
    {
        await using var rig = await Rig.ReadyTandemAsync(TwoSettings);
        rig.On("F2100001", "F3 10 0001 00 00 01 01 01").On("F2100002", "F3 10 0002 00 01 01 01 01");
        rig.Send("F5 10 02 0001 00 0002 01");
        await rig.AskedAsync("F2100002");
        await rig.SettleAsync();

        Assert.Equal(["F2100001", "F2100002"], rig.TakeSent());
        Assert.Equal((1, true), (rig.State("First").Value, rig.State("First").IsEnabled));
        Assert.Equal((1, false), (rig.State("Second").Value, rig.State("Second").IsEnabled));
    }

    /// <summary>However many changes arrive before the first query is acknowledged, one more query finds them all.</summary>
    [Fact]
    public async Task ManyChangesDuringAQuery_AreReadWithOneMore()
    {
        await using var rig = await Rig.ReadyTandemAsync(TwoSettings);
        rig.Device.Acknowledges = false;
        rig.Send("F5 10 01 0001 00");
        await rig.WaitingAsync("F2100001", 1.2);
        for (int i = 0; i < 20; i++)
        {
            await rig.ReceiveAsync("F5 10 01 0001 00");
            await Task.Delay(5, TestContext.Current.CancellationToken); // real time, for whatever the change has started
        }
        rig.Device.Acknowledges = true;
        rig.Clock.Advance(TimeSpan.FromSeconds(1.2));
        rig.Send("F5 10 01 0002 00"); // goes last
        await rig.AskedAsync("F2100002");
        await rig.SettleAsync();
        // The query, its resend, and the one for the changes since.
        Assert.Equal(["F2100001", "F2100001", "F2100001", "F2100002"], rig.TakeSent());
    }

    [Fact]
    public async Task AChangedSettingWithAControlNumber_IsReadAgain()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 20 01 02 FFFF 01 00 00", "06 20 02 00 'Voice'", "06 20 02 02 FFFF 01 00 00");
        rig.On("912002FFFF00", "92 20 02 FFFF 00 00 00 01 01 01");
        rig.Send("94 20 02 01 FFFF 00");
        await rig.AskedAsync("912002FFFF00");
        await rig.SettleAsync();
        Assert.Equal(["912002FFFF00"], rig.TakeSent());
        Assert.Equal(1, rig.State("Voice").Value);
    }

    [Fact]
    public async Task ChangedChoices_AreSwitchedOffAndOn_AndTheListIsReadOnce()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 00 'Field'", "06 12 02 FFFF 00" + TwoChoices);
        rig.On("9112FFFF00", "92 12 0102 00 00 00 00 00");
        rig.Send("94 12 03 0101 01 0102 00 FFFF 00");
        await rig.AskedAsync("9112FFFF00");
        await rig.SettleAsync();
        Assert.Equal(["9112FFFF00"], rig.TakeSent());
        Assert.Equal([0x0101], rig.State("Field").DisabledOptions);
        Assert.Equal((0x0102, true), (rig.State("Field").Value, rig.State("Field").IsEnabled));

        rig.Send("94 12 01 0101 00");
        await rig.AskedAsync("9112FFFF00");
        await rig.SettleAsync();
        Assert.Empty(rig.State("Field").DisabledOptions);
    }

    [Fact]
    public async Task ChangesToUnknownSettings_AreIgnored()
    {
        await using var rig = await Rig.ReadyTandemAsync(TwoSettings);
        foreach (string message in new[] { "F5 10 01 0009 00", "F5 11 01 0001 00", "94 10 01 0001 00", "F5 10 00", "F3 10 0009 00 00 01 01 01" }) rig.Send(message);
        rig.Send("F5 10 01 0002 00");
        await rig.AskedAsync("F2100002");
        Assert.Equal(["F2100002"], rig.TakeSent());
        Assert.Null(rig.Session.StateOf(rig.Control("First").Key));
    }

    // ------------------------------------------------------------------ writing

    [Fact]
    public async Task AChangeWithoutAnAnswer_StillCounts()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 00 'Field'", "06 12 02 FFFF 01 00 00");
        var write = rig.WriteAsync("Field", 1);
        await rig.LapseAsync("9112FFFF00", 2.5);
        Assert.True(await write);
        Assert.Equal(["9312FFFF010101", "9112FFFF00"], rig.TakeSent());
        Assert.Null(rig.Session.StateOf(rig.Control("Field").Key));
    }

    [Fact]
    public async Task AChangeTheDeviceNeverAcknowledges_IsReported()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 00 'Field'", "06 12 02 FFFF 01 00 00");
        rig.Device.Acknowledges = false;
        var write = rig.WriteAsync("Field", 1);
        for (int attempt = 1; attempt <= 10; attempt++) await rig.LapseAsync("9312FFFF010101", 1.2);
        Assert.False(await write);
        Assert.Equal(Enumerable.Repeat("9312FFFF010101", 10), rig.TakeSent());
        Assert.True(rig.Session.IsOpen);
    }

    [Fact]
    public async Task AControlFromAnotherSession_IsNotWritten()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 12 00 'Field'", "06 12 02 FFFF 01 00 00");
        var stranger = rig.Control("Field") with { Key = "sound:13:00:FFFF" };
        Assert.False(await rig.Session.WriteAsync(stranger, new ControlWrite { Value = 1 }, TestContext.Current.CancellationToken));
        Assert.Empty(rig.TakeSent());
    }
}
