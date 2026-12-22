using OpenSSC.Core.Codecs;
using OpenSSC.Core.Values;
using OpenSSC.ViewModels.Features.NoiseControl;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>Noise control, its optimiser and Speak-to-Chat, A6 to A11 (spec §4.9 and §5.3). The layouts themselves are in NoiseControlCodecTests.</summary>
public class NoiseControlCardTests
{
    private static void Pick(NoiseControlViewModel card, NoiseMode mode) => card.SelectedMode = card.Modes.Single(o => o.Mode == mode);

    // ------------------------------------------------------------------ A6, A7 noise control

    [Theory] // capability to layout: spec §5.1
    [InlineData(2, "T1 61", "T1 6601")]
    [InlineData(2, "T1 64", "T1 6613")]
    [InlineData(2, "T1 65", "T1 6614")]
    [InlineData(2, "T1 66", "T1 6621")]
    [InlineData(2, "T1 67", "T1 6622")]
    [InlineData(2, "T1 6A", "T1 6616")]
    [InlineData(2, "T1 6B", "T1 6617")]
    [InlineData(2, "T1 6C", "T1 6618")]
    [InlineData(2, "T1 6D", "T1 6619")]
    [InlineData(1, "T1 61", "T1 6601")]
    [InlineData(1, "T1 62", "T1 6602")]
    [InlineData(1, "T1 63", "T1 6603")]
    // Characterisation: with several, or none, declared the choice is OpenSSC's own.
    [InlineData(2, "T1 61 66 6B 6D", "T1 6619")]
    [InlineData(1, "T1 61 62 63", "T1 6602")]
    [InlineData(2, null, "T1 6617")]
    [InlineData(1, null, "T1 6602")]
    public void NoiseControl_AsksForItsLayout(int generation, string? capabilities, string query) =>
        Assert.Equal([query], CardBench.Queries(new CardBench(generation, capabilities).Card<NoiseControlViewModel>()));

    [Theory]
    [InlineData(2, "T1 61", "T1 6701010000", "Noise cancelling, Off", "")]
    [InlineData(2, "T1 65", "T1 67140101020014", "Noise cancelling, Ambient sound, Off", "level voice strength")]
    [InlineData(2, "T1 6B", "T1 67170101000014", "Noise cancelling, Ambient sound, Off", "level voice")]
    [InlineData(2, "T1 6D", "T1 671901010000140000", "Noise cancelling, Ambient sound, Off", "level voice adaptation")]
    [InlineData(2, "T1 66", "T1 672101010000", "Ambient sound, Off", "voice")]
    [InlineData(2, "T1 67", "T1 67220101000A", "Ambient sound, Off", "level voice")]
    [InlineData(1, "T1 62", "T1 6702110202010000", "Noise cancelling, Ambient sound, Off", "level voice")]
    [InlineData(1, "T1 63", "T1 670311000001000A", "Ambient sound, Off", "level voice")]
    public void NoiseControl_ShowsOnlyWhatTheLayoutHas(int generation, string capabilities, string reply, string modes, string controls)
    {
        var bench = new CardBench(generation, capabilities);
        var card = bench.Card<NoiseControlViewModel>();
        bench.Receive(reply);
        Assert.True(card.IsAvailable);
        Assert.Equal(modes, string.Join(", ", card.Modes.Select(m => m.Label)));
        Assert.Equal(controls, string.Join(' ', new[]
        {
            card.HasAmbientLevel ? "level" : null, card.HasVoiceFocus ? "voice" : null,
            card.HasStrength ? "strength" : null, card.HasAdaptation ? "adaptation" : null,
        }.Where(c => c is not null)));
    }

    [Fact] // layout 17, as observed on a WH-1000XM5
    public void NoiseControl_Layout17()
    {
        var bench = new CardBench(2, "T1 6B");
        var card = bench.Card<NoiseControlViewModel>();
        Assert.False(card.IsExperimental);
        bench.Receive("T1 67170101000014");
        Assert.Equal((NoiseMode.NoiseCancelling, 20, false), (card.Mode, card.AmbientLevel, card.VoiceFocus));

        Pick(card, NoiseMode.Ambient);
        bench.AssertSent("T1 68170101010014");
        bench.Receive("T1 69170101010014");
        card.VoiceFocus = true;
        bench.AssertSent("T1 68170101010114");
        bench.Receive("T1 69170101010114");
        card.AmbientLevel = 8;
        card.AmbientLevel = 5;
        bench.AssertSentAfter(250, "T1 68170101010105");
        bench.Receive("T1 69170101010105");
        Pick(card, NoiseMode.Off);
        bench.AssertSent("T1 68170100010105");
    }

    [Fact] // public WH-1000XM4 traffic
    public void NoiseControl_Generation1()
    {
        var bench = new CardBench(1, "T1 62");
        var card = bench.Card<NoiseControlViewModel>();
        bench.Receive("T1 6702110202010000");
        Assert.Equal((NoiseMode.NoiseCancelling, 10), (card.Mode, card.AmbientLevel)); // a level of 0 is no level

        Pick(card, NoiseMode.Ambient);
        bench.AssertSent("T1 680211020001000A");
        bench.Receive("T1 690211020001000A");
        card.AmbientLevel = 12;
        bench.AssertSentAfter(250, "T1 680211020001000C");
        bench.Receive("T1 690211020001000C");
        Pick(card, NoiseMode.Off);
        bench.AssertSent("T1 680200020001000C");
    }

    [Fact] // spec §5.3, strength codes
    public void NoiseControl_Strength()
    {
        var bench = new CardBench(2, "T1 6A");
        var card = bench.Card<NoiseControlViewModel>();
        bench.Receive("T1 6716010100020014");
        Assert.Equal(0x02, card.SelectedStrength!.Code);
        card.SelectedStrength = card.Strengths.Find(0x03);
        bench.AssertSent("T1 6816010100030014");
    }

    [Fact] // spec §5.3: 00 on, 01 off, 02 temporarily off
    public void NoiseControl_Adaptation()
    {
        var bench = new CardBench(2, "T1 6D");
        var card = bench.Card<NoiseControlViewModel>();
        bench.Receive("T1 671901010000140200");
        Assert.Equal((true, "Standard"), (card.AdaptationOn, card.SelectedSensitivity!.Label));
        card.AdaptationOn = false;
        bench.AssertSent("T1 681901010000140100");
        bench.Receive("T1 691901010000140100");
        card.SelectedSensitivity = card.AdaptationSensitivities.Find(0x02);
        bench.AssertSent("T1 681901010000140102");
    }

    [Fact]
    public void NoiseControl_NotificationUpdatesItAndAnnouncesTheMode()
    {
        var bench = new CardBench(2, "T1 6B");
        var card = bench.Card<NoiseControlViewModel>();
        bench.Receive("T1 67170101000014", "T1 69170001010014");
        Assert.True(card.IsChanging);
        bench.Receive("T1 69170101010014");
        Assert.False(card.IsChanging);
        Assert.Equal("Ambient sound", Assert.Single(bench.Notices).Text);
        bench.Receive("T1 69130101010105", "T2 69170101000001"); // another layout, another table
        Assert.Equal((NoiseMode.Ambient, 20), (card.Mode, card.AmbientLevel));

        Pick(card, NoiseMode.Off);
        bench.AssertSent("T1 68170100010014");
        bench.Receive("T1 69170100010014", "T1 69170101000014");
        Assert.Single(bench.Notices);
    }

    [Fact]
    public void NoiseControl_LevelsAboveTwentyWidenTheSlider()
    {
        var bench = new CardBench(2, "T1 6B");
        var card = bench.Card<NoiseControlViewModel>();
        bench.Receive("T1 67170101010019");
        Assert.Equal((25, 255), (card.AmbientLevel, card.AmbientLevelMaximum));
    }

    // ------------------------------------------------------------------ A8, A9 optimiser

    /// <summary>Generation 1 follows public traffic. Generation 2 is a characterisation: its offsets are inferred.</summary>
    [Theory]
    [InlineData(2, "T1 80", "T1 8200, T1 8600", "T1 840001", "T1 840000", "T1 8300", "T1 8500", "T1 87000A")]
    [InlineData(2, "T1 82", "T1 8202, T1 8602", "T1 840201", "T1 840200", "T1 8302", "T1 8502", "T1 89020A")]
    [InlineData(1, "T1 81", "T1 8201, T1 8601", "T1 84010001", "T1 84010000", "T1 830100", "T1 850100", "T1 870100000109")]
    public void Optimiser(int generation, string capabilities, string queries, string start, string cancel, string status, string progress, string result)
    {
        var bench = new CardBench(generation, capabilities);
        var card = bench.Card<NcOptimizerViewModel>();
        Assert.Equal(queries.Split(", "), CardBench.Queries(card));
        Assert.Equal(generation == 2, card.IsExperimental);

        bench.Receive(status + "00");
        Assert.True(card.IsAvailable && card.StartCommand.CanExecute(null) && !card.CancelCommand.CanExecute(null));
        card.StartCommand.Execute(null);
        bench.AssertSent(start);

        foreach (var (step, text) in new[] { ("01", "Measuring fit…"), ("02", "Measuring air pressure…"), ("10", "Optimising…") }) // spec §6.4
        {
            bench.Receive(progress + step);
            Assert.Equal((text, true), (card.ProgressText, card.IsRunning));
            Assert.False(card.StartCommand.CanExecute(null));
        }
        card.CancelCommand.Execute(null);
        bench.AssertSent(cancel);

        bench.Receive(progress + "11", result);
        Assert.Equal(("Finished", true), (card.ProgressText, card.IsIdle));
        Assert.StartsWith("Air pressure ", card.ResultText);
    }

    [Theory] // spec §5.3: 07 to 0A are 0.7 to 1.0 atmosphere
    [InlineData(2, "T1 80", "T1 87000A", true)]
    [InlineData(2, "T1 80", "T1 87000B", false)]
    [InlineData(2, "T1 81", "T1 87010A", false)] // this variant measures fit only
    [InlineData(1, "T1 81", "T1 870100000107", true)]
    [InlineData(1, "T1 81", "T1 870100000009", false)] // not measured
    [InlineData(1, "T1 81", "T1 87010000", false)]
    public void Optimiser_ShowsAMeasuredPressure(int generation, string capabilities, string result, bool shown)
    {
        var bench = new CardBench(generation, capabilities);
        bench.Receive(result);
        Assert.Equal(shown, bench.Card<NcOptimizerViewModel>().ResultText is not null);
    }

    // ------------------------------------------------------------------ A10, A11 Speak-to-Chat

    [Theory]
    [InlineData(2, "T1 F2", "T1 F002, T1 F602, T1 FA02")]
    [InlineData(2, "T1 FC", "T1 F60C, T1 FA0C")]
    [InlineData(2, "T1 F2 FC", "T1 F60C, T1 FA0C")]
    [InlineData(2, null, "T1 F002, T1 F602, T1 FA02")]
    [InlineData(1, "T1 F5", "T1 F605, T1 FA05")]
    public void SpeakToChat_Asks(int generation, string? capabilities, string queries) =>
        Assert.Equal(queries.Split(", "), CardBench.Queries(new CardBench(generation, capabilities).Card<ConversationDetectionViewModel>()));

    [Theory]
    [InlineData(2, "T1 F2", "T1 F7020001", "T1 F8020101", "T1 F9020101", "T1 F8020001")] // on/off, then the preview switch
    [InlineData(2, "T1 FC", "T1 F70C0001", "T1 F80C0101", "T1 F90C0101", "T1 F80C0001")]
    [InlineData(1, "T1 F5", "T1 F7050001", "T1 F8050100", "T1 F9050100", "T1 F8050101")] // reply 00, set 01, 01 = on
    public void SpeakToChat_Switch(int generation, string capabilities, string on, string setOff, string off, string setOn)
    {
        var bench = new CardBench(generation, capabilities);
        var card = bench.Card<ConversationDetectionViewModel>();
        bench.Receive(on);
        Assert.True(card.IsAvailable && card.IsOn);
        card.IsOn = false;
        bench.AssertSent(setOff);
        bench.Receive(on, off);
        Assert.False(card.IsOn);
        card.IsOn = true;
        bench.AssertSent(setOn);
    }

    [Fact] // the message that made the switch turn itself off on a WH-1000XM4
    public void SpeakToChat_IgnoresThePreviewSwitchOfGeneration1()
    {
        var bench = new CardBench(1, "T1 F5");
        var card = bench.Card<ConversationDetectionViewModel>();
        bench.Receive("T1 F7050200");
        Assert.False(card.IsAvailable);
        bench.Receive("T1 F7050001", "T1 F9050200");
        Assert.True(card.IsAvailable && card.IsOn);
    }

    [Theory] // sensitivity, voice emphasis (not on sub-function 0C), return time-out
    [InlineData(2, "T1 F2", "T1 FB02010002", true, "T1 FC02020002", "T1 FD02020002", "T1 FC02020102", "T1 FD02020102", "T1 FC02020103")]
    [InlineData(1, "T1 F5", "T1 FB0500010102", true, "T1 FC0500020102", "T1 FD0500020102", "T1 FC0500020002", "T1 FD0500020002", "T1 FC0500020003")]
    [InlineData(2, "T1 FC", "T1 FB0C0102", false, "T1 FC0C0202", "T1 FD0C0202", null, null, "T1 FC0C0203")]
    public void SpeakToChat_Details(int generation, string capabilities, string reply, bool hasEmphasis,
        string setSensitivity, string notifySensitivity, string? setEmphasis, string? notifyEmphasis, string setTimeout)
    {
        var bench = new CardBench(generation, capabilities);
        var card = bench.Card<ConversationDetectionViewModel>();
        bench.Receive(reply);
        Assert.Equal(("High", "Long", hasEmphasis, hasEmphasis),
            (card.SelectedSensitivity!.Label, card.SelectedTimeout!.Label, card.HasVoiceEmphasis, card.VoiceEmphasis));

        card.SelectedSensitivity = card.Sensitivities.Find(0x02);
        bench.AssertSent(setSensitivity);
        bench.Receive(notifySensitivity);
        if (setEmphasis is not null)
        {
            card.VoiceEmphasis = false;
            bench.AssertSent(setEmphasis);
            bench.Receive(notifyEmphasis!);
        }
        card.SelectedTimeout = card.Timeouts.Find(0x03);
        bench.AssertSent(setTimeout);
    }

    [Theory] // spec §4.9: the byte after the sensitivity is voice emphasis, unless the sub-function is 0C
    [InlineData(2, "T1 F2", "T1 FB020100")] // 00 is on in generation 2
    [InlineData(1, "T1 F5", "T1 FB05000101")]
    public void SpeakToChat_WithoutATimeoutShowsNone(int generation, string capabilities, string reply)
    {
        var bench = new CardBench(generation, capabilities);
        var card = bench.Card<ConversationDetectionViewModel>();
        bench.Receive(reply);
        Assert.True(card.HasVoiceEmphasis && card.VoiceEmphasis);
        Assert.Null(card.SelectedTimeout);
    }

    [Fact] // spec §4.9: preview support, then the short, middle and long durations
    public void SpeakToChat_ShowsTheDurationsTheDeviceGives()
    {
        var bench = new CardBench(2, "T1 F2");
        bench.Receive("T1 F102000F1E3C");
        Assert.Equal(["Short (15)", "Standard (30)", "Long (60)", "Don't end automatically"],
            bench.Card<ConversationDetectionViewModel>().Timeouts.Select(t => t.Label));
    }
}
