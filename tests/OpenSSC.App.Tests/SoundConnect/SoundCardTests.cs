using OpenSSC.Core.Values;
using OpenSSC.ViewModels.Features.Sound;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>Sound mode, equalisers and bass, A12 to A16 (spec §4.9 "Equaliser" and §5.4).</summary>
public class SoundCardTests
{
    // ------------------------------------------------------------------ A13, A14 equaliser

    [Theory] // the variant follows the capability (spec §5.1)
    [InlineData(2, "T1 50", "T1 5000, T1 5200, T1 5600", true, false)]
    [InlineData(2, "T1 52", "T1 5002, T1 5202, T1 5602", false, false)]
    [InlineData(2, "T1 53", "T1 5003, T1 5203, T1 5603", true, true)]
    [InlineData(2, "T1 57", "T1 5004, T1 5204, T1 5604", true, false)]
    [InlineData(2, "T1 50 53", "T1 5003, T1 5203, T1 5603", true, true)]
    [InlineData(2, null, "T1 5000, T1 5200, T1 5600", true, false)]
    [InlineData(1, "T1 51", "T1 5601", true, false)]
    [InlineData(1, "T1 53", "T1 5603", false, false)]
    [InlineData(1, "T1 51 53", "T1 5601", true, false)]
    [InlineData(1, null, "T1 5601", true, false)]
    public void Equaliser_AsksForItsVariant(int generation, string? capabilities, string queries, bool adjustable, bool bassMode)
    {
        var equaliser = new CardBench(generation, capabilities).Card<EqualizerViewModel>();
        Assert.Equal(queries.Split(", "), CardBench.Queries(equaliser));
        Assert.Equal((adjustable, bassMode), (equaliser.CanAdjustBands, equaliser.HasBassMode));
    }

    [Theory]
    [InlineData(2, "T1 50", "T1 570010060A0A0C0B090A", "T1 58001600", "T1 5600")]
    [InlineData(1, "T1 51", "T1 570110060A0A0C0B090A", "T1 58011600", "T1 5601")]
    [InlineData(2, "T1 57", "T1 570410060A0A0C0B090A", "T1 58041600", "T1 5604")]
    public void Equaliser_ShowsTheCurveAndSelectsPresets(int generation, string capabilities, string reply, string set, string readBack)
    {
        var bench = new CardBench(generation, capabilities);
        var equaliser = bench.Card<EqualizerViewModel>();
        bench.Receive(reply);

        Assert.True(equaliser.IsAvailable && equaliser.HasBands);
        Assert.Equal("Bright", equaliser.SelectedPreset!.Label);
        Assert.Equal(["Clear Bass 0", "400 0", "1k +2", "2.5k +1", "6.3k -1", "16k 0"], equaliser.Bands.Select(b => $"{b.Label} {b.ValueText}"));

        equaliser.SelectedPreset = equaliser.Presets.Find(0x16);
        bench.AssertSent(set, readBack); // the new preset's curve is read back
    }

    /// <summary>The card reads its setting again, and stops asking as soon as the device doesn't answer that either.</summary>
    [Fact]
    public void Equaliser_AsksOnceWhatTheDeviceHasWhenItIsSilent()
    {
        var bench = new CardBench(2, "T1 50");
        var equaliser = bench.Card<EqualizerViewModel>();
        bench.Receive("T1 570010060A0A0A0A0A0A");
        bench.Channel.Acknowledges = false;
        equaliser.SelectedPreset = equaliser.Presets.Find(0x16);
        bench.AssertSent("T1 58001600", "T1 5000");
        Assert.NotNull(equaliser.Problem);
    }

    [Fact]
    public void Equaliser_BandEditsGoToTheCustomCurveOnceTheSliderRests()
    {
        var bench = new CardBench(2, "T1 50");
        var equaliser = bench.Card<EqualizerViewModel>();
        bench.Receive("T1 570010060A0A0A0A0A0A");

        equaliser.Bands[0].Value = 3;
        bench.Clock.Advance(TimeSpan.FromMilliseconds(200));
        equaliser.Bands[0].Value = 5; // still moving: the wait starts again
        equaliser.Bands[5].Value = -10;
        Assert.Equal("Custom", equaliser.SelectedPreset!.Label);
        bench.AssertSentAfter(300, "T1 5800A0060F0A0A0A0A00");
    }

    [Fact]
    public void Equaliser_KeepsAUserPresetWhileItsBandsChange()
    {
        var bench = new CardBench(2, "T1 50");
        var equaliser = bench.Card<EqualizerViewModel>();
        bench.Receive("T1 5700A1060A0A0A0A0A0A");

        equaliser.Bands[1].Value = 1;
        bench.AssertSentAfter(300, "T1 5800A1060A0B0A0A0A0A");
        equaliser.ResetToFlatCommand.Execute(null);
        bench.AssertSent("T1 5800A1060A0A0A0A0A0A");
        bench.Clock.Advance(TimeSpan.FromSeconds(1));
        bench.AssertSent();
    }

    [Fact] // spec §4.9: sub-function 03 has the bass mode after the preset
    public void Equaliser_CarriesTheBassMode()
    {
        var bench = new CardBench(2, "T1 53");
        var equaliser = bench.Card<EqualizerViewModel>();
        bench.Receive("T1 57031001060A0A0A0A0A0A");
        Assert.Equal("Level 1", equaliser.SelectedBassMode!.Label);

        equaliser.SelectedBassMode = equaliser.BassModes.Find(0x02);
        bench.AssertSent("T1 5803100200");
        equaliser.SelectedPreset = equaliser.Presets.Find(0x14);
        bench.AssertSent("T1 5803140200", "T1 5603");
        equaliser.Bands[0].Value = 1;
        bench.AssertSentAfter(300, "T1 5803A002060B0A0A0A0A0A");
    }

    [Fact]
    public void Equaliser_NotificationUpdatesItAndAnnouncesTheChange()
    {
        var bench = new CardBench(2, "T1 50");
        var equaliser = bench.Card<EqualizerViewModel>();
        bench.Receive("T1 570010060A0A0A0A0A0A", "T1 590014060A0B0A0A0A0A");
        Assert.Equal(("Vocal", 1), (equaliser.SelectedPreset!.Label, equaliser.Bands[1].Value));
        Assert.Equal("Equaliser · Vocal", Assert.Single(bench.Notices).Text);

        equaliser.SelectedPreset = equaliser.Presets.Find(0x15);
        bench.AssertSent("T1 58001500", "T1 5600");
        bench.Receive("T1 590015060A0A0A0A0A0A", "T1 590016060A0A0A0A0A0A");
        Assert.Single(bench.Notices); // our own change, and what follows it, needs no flyout
    }

    [Theory] // spec §5.4, preset unavailable reason (sub-function 04)
    [InlineData("T1 53040100", "Unavailable during a call")]
    [InlineData("T1 55040102", "Unavailable while a playback profile is active")]
    [InlineData("T1 530401", "Not available right now")]
    public void Equaliser_SaysWhyItIsUnavailable(string status, string reason)
    {
        var bench = new CardBench(2, "T1 57");
        var equaliser = bench.Card<EqualizerViewModel>();
        bench.Receive("T1 5704100106", status);
        Assert.Equal((false, reason), (equaliser.IsEnabled, equaliser.DisplayDescription));
        bench.Receive("T1 550400");
        Assert.True(equaliser.IsEnabled);
    }

    [Theory] // spec §5.4: five and six bands centre on 10, ten bands on 6
    [InlineData("T1 570010050A0A0A0A14", "400, 1k, 2.5k, 6.3k, 16k", 10)]
    [InlineData("T1 5700100A06060606060606060600", "31, 63, 125, 250, 500, 1k, 2k, 4k, 8k, 16k", -6)]
    public void Equaliser_NamesTheKnownBandLayouts(string reply, string labels, int last)
    {
        var bench = new CardBench(2, "T1 50");
        bench.Receive(reply);
        var bands = bench.Card<EqualizerViewModel>().Bands;
        Assert.Equal((labels, last), (string.Join(", ", bands.Select(b => b.Label)), bands[^1].Value));
    }

    // ------------------------------------------------------------------ A15 custom equaliser

    /// <summary>The hint uses the name of the card it sends the user to.</summary>
    [Theory]
    [InlineData("ULT FIELD 7", "ULT mode")]
    [InlineData("Test device", "Sound mode")]
    public void CustomEqualiser_NamesTheOtherCard(string device, string title)
    {
        var bench = new CardBench(2, "T1 54 55", device);
        bench.Receive("T1 533101");
        Assert.Equal(title, bench.Card<SoundEffectViewModel>().Title);
        Assert.Equal($"Set {title} to Custom to adjust these bands", bench.Card<CustomEqViewModel>().DisplayDescription);
    }

    [Fact] // layout confirmed on a ULT FIELD 7
    public void CustomEqualiser()
    {
        var bench = new CardBench(2, "T1 55");
        var custom = bench.Card<CustomEqViewModel>();
        Assert.Equal(["T1 5031", "T1 5A31", "T1 5231", "T1 5631"], CardBench.Queries(custom));

        bench.Receive("T1 51310715", "T1 5B310701003F0100A00101900103E8010BB8011770013E80", "T1 533101");
        Assert.Equal(["63", "160", "400", "1k", "3k", "6k", "16k"], custom.Bands.Select(b => b.Label));
        Assert.False(custom.IsAvailable);
        Assert.Equal("Set Sound mode to Custom to adjust these bands", custom.DisplayDescription);

        bench.Receive("T1 5731070A0C0D0A090A0B", "T1 553100");
        Assert.True(custom.IsAvailable && custom.IsEnabled);
        Assert.Equal([0, 2, 3, 0, -1, 0, 1], custom.Bands.Select(b => b.Value));
        Assert.All(custom.Bands, b => Assert.Equal((-10, 10), (b.Minimum, b.Maximum)));

        custom.Bands[0].Value = 10;
        custom.Bands[6].Value = -10;
        bench.AssertSentAfter(300, "T1 583107140C0D0A090A00");
        bench.Receive("T1 593107140C0D0A090A01");
        Assert.Equal(-9, custom.Bands[6].Value);
        custom.ResetToFlatCommand.Execute(null);
        bench.AssertSent("T1 5831070A0A0A0A0A0A0A");
    }

    [Fact]
    public void CustomEqualiser_UsesTheStepsTheDeviceReports()
    {
        var bench = new CardBench(2, "T1 55");
        var custom = bench.Card<CustomEqViewModel>();
        bench.Receive("T1 5131020D", "T1 573102060C"); // 13 steps: 6 is the middle
        Assert.Equal(["Band 1 0 6", "Band 2 6 6"], custom.Bands.Select(b => $"{b.Label} {b.Value} {b.Maximum}"));
        custom.Bands[0].Value = -6;
        bench.AssertSentAfter(300, "T1 583102000C");
    }

    // ------------------------------------------------------------------ A16 bass level

    [Theory]
    [InlineData(2, "T1 51", "01", true)]
    [InlineData(1, "T1 52", "02", false)]
    public void BassLevel(int generation, string capabilities, string sub, bool experimental)
    {
        var bench = new CardBench(generation, capabilities);
        var bass = bench.Card<BassLevelViewModel>();
        Assert.Equal([$"T1 50{sub}", $"T1 56{sub}"], CardBench.Queries(bass));
        Assert.Equal(experimental, bass.IsExperimental);

        bench.Receive($"T1 51{sub}F60A", $"T1 57{sub}FD"); // -10 to 10, now -3
        Assert.Equal((true, -10, 10, -3), (bass.IsAvailable, bass.Minimum, bass.Maximum, bass.Level));

        bass.Level = 5;
        bass.Level = -10;
        bench.AssertSentAfter(250, $"T1 58{sub}F6");
        bench.Receive($"T1 59{sub}07", $"T1 59{sub}"); // the second one carries no level
        Assert.Equal(7, bass.Level);
        bench.Receive($"T1 59{sub}7F");
        Assert.Equal(10, bass.Level); // kept within the device's range
    }

    // ------------------------------------------------------------------ A12 sound mode

    [Theory] // the ULT names go with the series (spec §5.9) or the device's name
    [InlineData("SRS-XB100", null, "T1 54", "Sound mode", "None, Bass mode 1, Bass mode 2")]
    [InlineData("SRS-XB100", null, "T1 54 55", "Sound mode", "None, Bass mode 1, Bass mode 2, Custom")]
    [InlineData("ULT FIELD 7", null, "T1 54 55", "ULT mode", "Off, ULT 1 · Deep bass, ULT 2 · Punchy bass, Custom")]
    [InlineData("My speaker", 0x11, "T1 54", "ULT mode", "Off, ULT 1 · Deep bass, ULT 2 · Punchy bass")]
    public void SoundMode_IsNamedAfterTheDevice(string name, int? series, string capabilities, string title, string options)
    {
        var mode = new CardBench(2, capabilities, name, (byte?)series).Card<SoundEffectViewModel>();
        Assert.Equal((title, options), (mode.Title, string.Join(", ", mode.Options.Select(o => o.Label))));
    }

    [Fact]
    public void SoundMode_SendsTheChosenCode()
    {
        var bench = new CardBench(2, "T1 54 55", "ULT FIELD 7");
        var mode = bench.Card<SoundEffectViewModel>();
        Assert.Equal(["T1 5030", "T1 5630"], CardBench.Queries(mode));

        bench.Receive("T1 573002");
        Assert.Equal((true, 0x02), (mode.IsAvailable, mode.Selected!.Code));
        mode.Selected = mode.Options.Find(0x04);
        bench.AssertSent("T1 583004");

        bench.Clock.Advance(TimeSpan.FromSeconds(5));
        bench.Receive("T1 593003");
        Assert.Equal("ULT 2 · Punchy bass", mode.Selected!.Label);
        Assert.Equal("ULT 2 · Punchy bass", Assert.Single(bench.Notices).Text);
    }

    #region Characterisation: records what the code sends today, not confirmed by a source

    [Fact] // the codes are in the spec (§5.4), the list's layout isn't
    public void SoundMode_OffersWhatTheDeviceLists()
    {
        var bench = new CardBench(2, "T1 54");
        var mode = bench.Card<SoundEffectViewModel>();
        bench.Receive("T1 573002", "T1 51300400020506");
        Assert.Equal(["None", "Bass mode 1", "Flat", "Venue"], mode.Options.Select(o => o.Label));
        Assert.Equal(0x02, mode.Selected!.Code);
        bench.Receive("T1 5130030102"); // a count that doesn't fit is no list
        Assert.Equal(4, mode.Options.Count);
        bench.Receive("T1 593042");
        Assert.Equal("Effect 0x42", mode.Selected!.Label);
    }

    #endregion
}
