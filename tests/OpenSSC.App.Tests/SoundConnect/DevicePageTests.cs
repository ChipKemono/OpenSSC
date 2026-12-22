using OpenSSC.ViewModels;
using OpenSSC.ViewModels.Features.General;
using OpenSSC.ViewModels.Features.Generic;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>What the device page itself handles: the order of the first queries, the header (A1 to A5) and the device's questions (A30).</summary>
public class DevicePageTests
{
    private static T Card<T>(DeviceViewModel page) => page.Sections.SelectMany(s => s.Features).OfType<T>().Single();

    [Theory] // battery and header first, then the cards in their order
    [InlineData(2, "12 13 20 6B E2", "46", "T1 2200, T1 1202, T1 1203, T1 6617, T1 E201, T1 E601, T2 4230, T2 4630")]
    [InlineData(2, "21 22", "", "T1 2201, T1 2202")]
    [InlineData(1, "11 12 13 62 E2 39", "", "T1 1000, T1 1800, T1 1400, T1 6602, T1 E602, T2 460101")]
    public Task FirstQueries(int generation, string capabilities1, string capabilities2, string queries) => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(generation, capabilities1, capabilities2);
        await using var page = await device.ConnectAsync();
        var expected = queries.Split(", ");
        Assert.Equal(expected, await device.NextAsync(expected.Length));
        await Eventually.TrueAsync(() => page.IsConnected && !page.IsLoadingFeatures, "the page finished loading");
        Assert.Equal(("TEST", "1.0.0"), (page.ReportedModel, page.FirmwareVersion));
    });

    [Fact]
    public Task Battery_IsReadAgainEveryMinute() => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(2, "20 6B", replies: new() { ["T1 2200"] = "23005000" });
        await using var page = await device.ConnectAsync();
        Assert.Equal(["T1 2200", "T1 6617"], await device.NextAsync(2));
        await device.Clock.PassAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(["T1 2200"], await device.NextAsync(1));
        Assert.Equal("80%", page.Battery.SummaryText);
    });

    [Theory] // codec names and upscaling variants: spec §5.2
    [InlineData(2, "T1 130210", "LDAC", null)]
    [InlineData(2, "T1 150201", "SBC", null)]
    [InlineData(2, "T1 130230", "LC3", null)]
    [InlineData(2, "T1 13030201", null, "DSEE Extreme active")]
    [InlineData(2, "T1 15030301", null, "DSEE Ultimate active")]
    [InlineData(1, "T1 190010", "LDAC", null)]
    [InlineData(1, "T1 1B0002", "AAC", null)]
    [InlineData(1, "T1 15000001", null, "DSEE HX active")]
    [InlineData(1, "T1 17000101", null, "DSEE active")]
    public Task Header_ShowsCodecAndUpscaling(int generation, string message, string? codec, string? upscaling) => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(generation, "12 13");
        await using var page = await device.ConnectAsync();
        await device.NextAsync(2);
        device.Send(message);
        await Eventually.TrueAsync(() => page.Codec is not null || page.UpscalingText is not null, "the header changed");
        Assert.Equal((codec, upscaling), (page.Codec, page.UpscalingText));

        if (upscaling is null) return;
        device.Send(message[..^2] + "02"); // valid, but not working on this stream
        await Eventually.TrueAsync(() => page.UpscalingText is null, "the upscaling text went away");
    });

    [Fact]
    public Task Header_ShowsEveryBattery() => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(2, "22 29", replies: new() { ["T1 2209"] = "2309460041011400", ["T1 2202"] = "23022800" });
        await using var page = await device.ConnectAsync();
        Assert.Equal(["T1 2209", "T1 2202"], await device.NextAsync(2));
        await Eventually.TrueAsync(() => page.Battery.Items.Count == 3, "all three batteries are shown");
        Assert.Equal(["Left 70%", "Right 65%", "Case 40%"], page.Battery.Items.Select(b => $"{b.Label} {b.Text}"));
        Assert.Equal(65, page.Battery.PrimaryLevel); // the lower earbud
        device.Send("T1 2509100014001400");
        await Eventually.TrueAsync(() => page.Battery.PrimaryLevel == 16, "the notification arrived");
    });

    // ------------------------------------------------------------------ A30 questions

    [Theory] // spec §4.9: 00 no, 01 yes; for a side 01 left, 02 right
    [InlineData(2, "T1 99008401", "yes", "T1 98008401", "Turn on STAMINA mode? [Turn on/Cancel]")]
    [InlineData(2, "T1 99008401", "no", "T1 98008400", "Turn on STAMINA mode? [Turn on/Cancel]")]
    [InlineData(2, "T1 99010601", "yes", "T1 98010601", "Change multipoint? [Continue/Not now]")]
    [InlineData(2, "T1 99010601", "no", "T1 98010600", "Change multipoint? [Continue/Not now]")]
    [InlineData(2, "T1 99020001", "left", "T1 98020001", "Scripted [Left/Right]")]
    [InlineData(2, "T1 99020001", "right", "T1 98020002", "Scripted [Left/Right]")]
    [InlineData(2, "T1 99020001", "no", "T1 98020000", "Scripted [Left/Right]")]
    [InlineData(1, "T1 99010601", "yes", "T1 98010601", "Turn on multipoint? [Continue/Not now]")]
    [InlineData(1, "T1 99010701", "no", "T1 98010700", "Turn off multipoint? [Continue/Not now]")]
    [InlineData(1, "T1 99020601", "yes", "T1 98020601", "Turn on multipoint? [Continue/Not now]")] // choosing a side is generation 2 only
    public Task Question_IsAskedAndAnswered(int generation, string question, string answer, string expected, string asked) =>
        AssertAnswerAsync(generation, question, answer, expected, asked);

    #region Characterisation: records what the code sends today, not confirmed by a source

    [Theory] // codes without known words, action 00 (only to be read) and a missing action
    [InlineData(2, "T1 9900EE01", "yes", "T1 9800EE01", "Scripted [Continue/Not now]")]
    [InlineData(1, "T1 9900EE01", "no", "T1 9800EE00", "Scripted [Continue/Not now]")]
    [InlineData(2, "T1 99000200", "no", "T1 98000201", "Disconnect for the firmware update?")]
    [InlineData(1, "T1 9900EE00", "no", "T1 9800EE01", "Scripted")]
    [InlineData(2, "T1 990084", "no", "T1 98008400", "Turn on STAMINA mode? [Turn on/Cancel]")]
    public Task Question_OfAnUnusualKindIsAnswered(int generation, string question, string answer, string expected, string asked) =>
        AssertAnswerAsync(generation, question, answer, expected, asked);

    #endregion

    private static Task AssertAnswerAsync(int generation, string question, string answer, string expected, string asked) => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(generation, "");
        device.Dialogs.Answer = answer;
        await using var page = await device.ConnectAsync();
        device.Send(question);
        Assert.Equal([expected], await device.NextAsync(1));
        Assert.Equal([asked], device.Dialogs.Asked);
    });

    /// <summary>The device can ask before the page has the session. It would wait for an answer for ever.</summary>
    [Fact]
    public Task Question_DuringSetUpIsAnsweredAfterIt() => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(2, "", replies: new() { ["T1 0402"] = "050205312E302E30|9900EE01" });
        await using var page = await device.ConnectAsync();
        Assert.Equal(["T1 9800EE01"], await device.NextAsync(1).WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Single(device.Dialogs.Asked);
    });

    [Fact]
    public Task Question_CutShortIsIgnored() => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(2, "");
        await using var page = await device.ConnectAsync();
        device.Send("T1 9900");
        device.Send("T2 99008401"); // table 2 has no questions
        device.Send("T1 99008301");
        Assert.Equal(["T1 98008301"], await device.NextAsync(1));
        Assert.Single(device.Dialogs.Asked);
    });

    [Theory] // after a no, the setting that led to the question is read again; after a yes the device reports it
    [InlineData("no", "T1 98008400, T1 220E, T1 260E")]
    [InlineData("yes", "T1 98008401")]
    public Task Question_AfterANoTheSettingIsReadAgain(string answer, string sent) => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(2, "2C 2E", replies: new() { ["T1 260C"] = "270C01", ["T1 260E"] = "270E01" });
        device.Dialogs.Answer = answer;
        await using var page = await device.ConnectAsync();
        Assert.Equal(["T1 220C", "T1 260C", "T1 220E", "T1 260E"], await device.NextAsync(4));
        var stamina = await StaminaAsync(page);
        stamina.IsOn = true;
        Assert.Equal(["T1 280E00"], await device.NextAsync(1));

        device.Send("T1 99008401");
        var expected = sent.Split(", ");
        Assert.Equal(expected, await device.NextAsync(expected.Length));
        if (answer == "no") await Eventually.TrueAsync(() => !stamina.IsOn, "the switch went back");
        Assert.Equal(answer == "yes", stamina.IsOn);
    });

    private static async Task<ToggleSettingViewModel> StaminaAsync(DeviceViewModel page)
    {
        ToggleSettingViewModel? Find() => page.Sections.SelectMany(s => s.Features).OfType<ToggleSettingViewModel>().SingleOrDefault(c => c.Title == "Extended battery life");
        await Eventually.TrueAsync(() => Find() is { IsAvailable: true }, "the setting is shown");
        return Find()!;
    }

    [Fact] // generation 1: multipoint is a setting the device describes, alerts 06 and 07 (public WH-1000XM4 traffic)
    public Task Question_Generation1ReadsTheSettingAgain() => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(1, "D2", replies: new() { ["T1 D6D2"] = "D7D20100" });
        device.Dialogs.Answer = "no";
        await using var page = await device.ConnectAsync();
        Assert.Equal(["T1 D0D2", "T1 D6D2"], await device.NextAsync(2));
        await Eventually.TrueAsync(() => page.Sections.SelectMany(s => s.Features).Any(f => f is GeneralSettingViewModel { IsAvailable: true }), "the setting is shown");
        Card<GeneralSettingViewModel>(page).IsOn = true;
        device.Send("T1 99010601");
        Assert.Equal(["T1 D8D20101", "T1 98010600", "T1 D0D2", "T1 D6D2"], await device.NextAsync(4));
        await Eventually.TrueAsync(() => !Card<GeneralSettingViewModel>(page).IsOn, "the switch went back");
    });

    [Fact]
    public Task Question_AboutAnOlderChangeReadsNothingAgain() => SingleThreadContext.RunAsync(async () =>
    {
        var device = new ScriptedDevice(1, "D2", replies: new() { ["T1 D6D2"] = "D7D20100" });
        device.Dialogs.Answer = "no";
        await using var page = await device.ConnectAsync();
        await device.NextAsync(2);
        await Eventually.TrueAsync(() => page.Sections.SelectMany(s => s.Features).Any(f => f is GeneralSettingViewModel { IsAvailable: true }), "the setting is shown");
        Card<GeneralSettingViewModel>(page).IsOn = true;
        Assert.Equal(["T1 D8D20101"], await device.NextAsync(1));
        // Let the acknowledgement arrive first, or the time that passes makes the app send again.
        await Eventually.TrueAsync(() => device.Clock.Armed.All(t => t > TimeSpan.FromSeconds(1.2)), "the set was acknowledged");
        device.Clock.Advance(TimeSpan.FromSeconds(3));
        device.Send("T1 99010601");
        device.Send("T1 99010701");
        Assert.Equal(["T1 98010600", "T1 98010700"], await device.NextAsync(2));
    });
}
