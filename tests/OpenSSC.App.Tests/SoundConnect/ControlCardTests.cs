using OpenSSC.Core.Values;
using OpenSSC.ViewModels.Features.Controls;
using OpenSSC.ViewModels.Features.Lighting;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>Buttons, playback, calls and speaker lights, A17 to A22 (spec §4.9, §5.7 and §5.11).</summary>
public class ControlCardTests
{
    // ------------------------------------------------------------------ A17 buttons and touch

    [Theory] // a count, then one code per key
    [InlineData(2, "T1 F3", "T1 F203, T1 F603", "T1 F703022030", "T1 F803023130", "T1 F90302FF30")]
    [InlineData(2, "T1 FE", "T1 F20E, T1 F60E", "T1 F70E022030", "T1 F80E023130", "T1 F90E02FF30")]
    [InlineData(2, "T1 F3 FE", "T1 F20E, T1 F60E", "T1 F70E022030", "T1 F80E023130", "T1 F90E02FF30")]
    [InlineData(1, "T1 F6", "T1 F606", "T1 F706022030", "T1 F806023130", "T1 F90602FF30")]
    public void Keys(int generation, string capabilities, string queries, string reply, string set, string notification)
    {
        var bench = new CardBench(generation, capabilities, "WF-1000XM4");
        var card = bench.Card<KeyAssignmentViewModel>();
        Assert.Equal(queries.Split(", "), CardBench.Queries(card));

        bench.Receive(reply);
        Assert.True(card.IsAvailable);
        Assert.Equal(["Left earbud: Play, pause and skip", "Right earbud: Phone's voice assistant"], card.Keys.Select(k => $"{k.Label}: {k.Selected!.Label}"));

        card.Keys[0].Selected = card.Keys[0].Options.Find(0x31);
        bench.AssertSent(set);
        bench.Receive(notification);
        Assert.Equal("No function", card.Keys[0].Selected!.Label);
    }

    [Theory] // spec §5.7: the presets differ between generations
    [InlineData(2, "T1 F3", "T1 F7030135", "Quick access 1")]
    [InlineData(2, "T1 F3", "T1 F703013E", "Quick access 1 (limited on LE Audio)")]
    [InlineData(2, "T1 F3", "T1 F7030199", "Preset 0x99")]
    [InlineData(1, "T1 F6", "T1 F7060133", "Tencent Xiaowei")]
    [InlineData(1, "T1 F6", "T1 F7060135", "Preset 0x35")]
    public void Keys_AddAnUnlistedPresetToTheChoices(int generation, string capabilities, string reply, string label)
    {
        var bench = new CardBench(generation, capabilities);
        bench.Receive(reply);
        var key = Assert.Single(bench.Card<KeyAssignmentViewModel>().Keys);
        Assert.Equal(("Custom button", label), (key.Label, key.Selected!.Label));
        Assert.Equal("No function", key.Options[^1].Label);
    }

    [Theory]
    [InlineData("T1 F70302")]     // no codes
    [InlineData("T1 F7030220")]   // one missing
    [InlineData("T1 F70300")]     // no keys
    [InlineData("T1 F70309202020202020202020")] // more keys than any device has
    public void Keys_IgnoreImplausibleMessages(string message)
    {
        var bench = new CardBench(2, "T1 F3");
        bench.Receive(message);
        Assert.False(bench.Card<KeyAssignmentViewModel>().IsAvailable);
    }

    [Theory] // spec §4.9: "one availability byte per key". The answer to the first query comes before the keys are known.
    [InlineData("T1 F703022030", "T1 F5030001")]
    [InlineData("T1 F3030001", "T1 F703022030")]
    public void Keys_FollowTheirAvailability(string first, string second)
    {
        var bench = new CardBench(2, "T1 F3");
        bench.Receive(first, second);
        Assert.Equal([true, false], bench.Card<KeyAssignmentViewModel>().Keys.Select(k => k.IsEnabled));
    }

    // ------------------------------------------------------------------ A18, A19 volume and playback

    /// <summary>Volume layouts are in the spec (§4.9). The transport sub-function is a characterisation: the code infers it.</summary>
    [Theory]
    [InlineData("T1 A1", "T1 A020, T1 A620, T1 A201", "20", "", "", "01")]
    [InlineData("T1 A2", "T1 A020, T1 A630, T1 A202", "30", "00", "01", "02")]
    [InlineData("T1 A3", "T1 A020, T1 A630, T1 A203", "30", "00", "01", "03")]
    [InlineData("T1 A4", "T1 A020, T1 A620, T1 A204", "20", "", "", "04")]
    public void Playback(string capabilities, string queries, string sub, string sound, string muted, string transport)
    {
        var bench = new CardBench(2, capabilities);
        var card = bench.Card<PlaybackViewModel>();
        Assert.Equal(queries.Split(", "), CardBench.Queries(card));

        bench.Receive("T1 A120321E", $"T1 A7{sub}14{sound}");
        Assert.Equal((50, 20, false), (card.VolumeMaximum, card.Volume, card.IsMuted));
        Assert.Equal((true, muted != "", false), (card.HasVolume, card.HasMute, card.HasTransport));

        card.Volume = 30;
        card.Volume = 25;
        bench.AssertSentAfter(200, $"T1 A8{sub}19{sound}");
        bench.Receive($"T1 A9{sub}19{sound}");
        if (muted != "")
        {
            card.IsMuted = true;
            bench.AssertSent($"T1 A8{sub}19{muted}");
            bench.Receive($"T1 A9{sub}07{muted}");
            Assert.Equal((7, true), (card.Volume, card.IsMuted));
        }

        // Spec §5.7: states 01 playing, 02 paused, 03 stopped; commands 01 pause, 02 next, 03 previous, 07 play.
        bench.Receive($"T1 A3{transport}02");
        Assert.Equal((true, false, "Paused"), (card.HasTransport, card.IsPlaying, card.PlaybackText));
        card.PlayPauseCommand.Execute(null);
        bench.AssertSent($"T1 A4{transport}07");
        bench.Receive($"T1 A5{transport}01");
        card.PlayPauseCommand.Execute(null);
        card.NextCommand.Execute(null);
        card.PreviousCommand.Execute(null);
        bench.AssertSent($"T1 A4{transport}01", $"T1 A4{transport}02", $"T1 A4{transport}03");
    }

    // ------------------------------------------------------------------ A20 calls

    #region Characterisation: records what the code sends today, not confirmed by a source

    /// <summary>The spec gives the fields and their range (§5.7) but not where they sit.</summary>
    [Fact]
    public void Calls()
    {
        var bench = new CardBench(2, "T1 F8");
        var card = bench.Card<CallSettingsViewModel>();
        Assert.Equal(["T1 F008", "T1 F608"], CardBench.Queries(card));

        bench.Receive("T1 F108051E", "T1 F708020A");
        Assert.Equal((5, 30, 2, 10), (card.OwnVoiceMaximum, card.CallVolumeMaximum, card.OwnVoiceLevel, card.CallVolume));
        card.OwnVoiceLevel = 4;
        card.CallVolume = 12;
        bench.AssertSentAfter(250, "T1 F808040C");
        bench.Receive("T1 F908FFFF");
        Assert.Equal((5, 30), (card.OwnVoiceLevel, card.CallVolume));
    }

    [Fact]
    public void Calls_WithoutACallVolume()
    {
        var bench = new CardBench(2, "T1 F8");
        var card = bench.Card<CallSettingsViewModel>();
        bench.Receive("T1 F70802");
        Assert.False(card.HasCallVolume);
        card.OwnVoiceLevel = 1;
        bench.AssertSentAfter(250, "T1 F80801");
    }

    #endregion

    // ------------------------------------------------------------------ A21 lights

    [Fact] // confirmed on a ULT FIELD 7
    public void Lights()
    {
        var bench = new CardBench(2, "T2 FC");
        var card = bench.Card<LightingViewModel>();
        Assert.Equal(["T2 F00E", "T2 F20E", "T2 F60E"], CardBench.Queries(card));

        bench.Receive("T2 F10E0400020311", "T2 F30E00", "T2 F70E03");
        Assert.Equal(["Rave", "Chill", "Calm daylight"], card.Modes.Select(m => m.Label));
        Assert.Equal((true, true, "Chill"), (card.IsAvailable, card.LightsOn, card.SelectedMode!.Label));

        card.SelectedMode = card.Modes.Find(0x02);
        bench.AssertSent("T2 F80E02");
        card.LightsOn = false;
        bench.AssertSent("T2 F80E00");
        card.LightsOn = true; // back to the mode it had
        bench.AssertSent("T2 F80E02");
        card.LightsOn = false;
        bench.AssertSent("T2 F80E00");
        card.SelectedMode = card.Modes.Find(0x11); // choosing a mode turns the lights on, with one message
        bench.AssertSent("T2 F80E11");
        Assert.True(card.LightsOn);

        bench.Clock.Advance(TimeSpan.FromSeconds(5));
        bench.Receive("T2 F90E00", "T2 F90E12", "T2 F50E01");
        Assert.Equal((false, "Mode 18"), (card.IsEnabled, card.SelectedMode!.Label));
        Assert.Equal(["Lights off", "Lights · Mode 18"], bench.Notices.Select(n => n.Text));
    }

    // ------------------------------------------------------------------ A22 DJ effects

    [Theory] // the variant with reasons has its status in sub-function 03
    [InlineData("T2 70", "T2 7000, T2 7200, T2 7600")]
    [InlineData("T2 73", "T2 7000, T2 7203, T2 7600")]
    public void DjEffects_Ask(string capabilities, string queries) =>
        Assert.Equal(queries.Split(", "), CardBench.Queries(new CardBench(2, capabilities).Card<DjEffectViewModel>()));

    #region Characterisation: records what the code sends today, not confirmed by a source

    /// <summary>The effect codes are in the spec (§5.11), the layouts come from the public protocol headers through the code.</summary>
    [Fact]
    public void DjEffects()
    {
        var bench = new CardBench(2, "T2 70");
        var card = bench.Card<DjEffectViewModel>();
        bench.Receive("T2 710003010203", "T2 730000", "T2 7600"); // our own query isn't an answer
        Assert.False(card.IsAvailable);
        bench.Receive("T2 7700000A0B");
        Assert.Equal(["Off", "Isolator", "Flanger", "Sampler · Drums"], card.Effects.Select(e => e.Label));

        card.PadPressed(0.5, 0.5); // no effect chosen: the pad does nothing
        bench.AssertSent();
        card.SelectedEffect = card.Effects.Find(0x01);
        bench.AssertSent("T2 7800010A0B"); // the band levels after the effect stay
        card.PadPressed(0, 1); // bottom left
        card.PadPressed(1, 1); // a second finger
        bench.AssertSent("T2 7C00000000");
        card.PadReleased();
        card.PadReleased();
        bench.AssertSent("T2 7C00010000");
        card.PadPressed(1, 0); // top right
        card.PadReleased();
        bench.AssertSent("T2 7C0000FFFF", "T2 7C0001FFFF");

        bench.Clock.Advance(TimeSpan.FromSeconds(5));
        bench.Receive("T2 7900000A0B");
        Assert.Equal("DJ effects off", Assert.Single(bench.Notices).Text);
    }

    [Theory] // spec §5.11, party feature disabled reason
    [InlineData("T2 7303010001 00", "Unavailable while TV sound booster is on")]
    [InlineData("T2 7503010001 01", "Unavailable while demonstration mode is on")]
    [InlineData("T2 75030100", "DJ effects can't be used right now")]
    public void DjEffects_SayWhatBlocksThem(string status, string reason)
    {
        var bench = new CardBench(2, "T2 73");
        var card = bench.Card<DjEffectViewModel>();
        bench.Receive("T2 770001", status);
        Assert.Equal(reason, card.DisplayDescription);
        card.PadPressed(0, 0);
        bench.AssertSent();
    }

    #endregion
}
