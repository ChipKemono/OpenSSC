using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Simulation;
using OpenSSC.ViewModels;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.Connections;
using OpenSSC.ViewModels.Features.Controls;
using OpenSSC.ViewModels.Features.General;
using OpenSSC.ViewModels.Features.Generic;
using OpenSSC.ViewModels.Features.Lighting;
using OpenSSC.ViewModels.Features.NoiseControl;
using OpenSSC.ViewModels.Features.Sound;
using static OpenSSC.AppTests.TestSupport;

namespace OpenSSC.AppTests;

/// <summary>Feature view-models end to end: real sessions against simulated devices.</summary>
public class FeatureTests
{
    private static T Feature<T>(DeviceViewModel device) where T : FeatureViewModel =>
        device.Sections.SelectMany(s => s.Features).OfType<T>().Single();

    private static IEnumerable<FeatureViewModel> Visible(DeviceViewModel device) =>
        device.Sections.SelectMany(s => s.Features).Where(f => f.IsAvailable);

    private static bool Sent(SimulatedDevice device, ControlTable table, string hex)
    {
        lock (device.Received)
            return device.Received.Any(m => m.Table == table && Convert.ToHexString(m.Payload) == hex);
    }

    [Fact]
    public Task OverEarGen2_BuildsCardsFromCapabilities() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WH-1000XM5", SimulatedProfiles.OverEarGen2("WH-1000XM5"));
        var device = await ConnectAsync(endpoint);

        Assert.Equal(80, device.Battery.PrimaryLevel);
        Assert.Equal("LDAC", device.Codec);
        Assert.Equal([FeatureSection.Sound, FeatureSection.NoiseControl, FeatureSection.Controls, FeatureSection.Connections, FeatureSection.Power, FeatureSection.System],
            device.Sections.Select(s => s.Section));

        var noise = Feature<NoiseControlViewModel>(device);
        Assert.True(noise.IsAvailable);
        Assert.Equal(3, noise.Modes.Count);
        Assert.Equal(10, noise.AmbientLevel);

        var eq = Feature<EqualizerViewModel>(device);
        Assert.Equal("Bright", eq.SelectedPreset?.Label);
        Assert.Equal(["Clear Bass", "400", "1k", "2.5k", "6.3k", "16k"], eq.Bands.Select(b => b.Label));
        Assert.Equal(2, eq.Bands[1].Value);

        Assert.Equal("Touch sensor control panel", Feature<GeneralSettingViewModel>(device).Title);
        Assert.True(Feature<GeneralSettingViewModel>(device).IsOn);
        Assert.Contains(Visible(device), f => f.Title == "Pause when taken off");
        Assert.Contains(Visible(device), f => f.Title == "Bluetooth connection quality");
        Assert.Contains(Visible(device), f => f is ConversationDetectionViewModel { HasDetails: true });
        await device.DisposeAsync();
    });

    [Fact]
    public Task NoiseControl_SwitchingModeWritesLayout17() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WH-1000XM5", SimulatedProfiles.OverEarGen2("WH-1000XM5"));
        var device = await ConnectAsync(endpoint);
        var noise = Feature<NoiseControlViewModel>(device);

        noise.SelectedMode = noise.Modes.Single(m => m.Mode == NoiseMode.Ambient);
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "6817010101000A"));
        await WaitUntil(() => noise.IsAmbient);

        noise.VoiceFocus = true;
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "6817010101010A"));
        await device.DisposeAsync();
    });

    [Fact]
    public Task GenericToggle_WritesOnlyItsValueByte() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WH-1000XM5", SimulatedProfiles.OverEarGen2("WH-1000XM5"));
        var device = await ConnectAsync(endpoint);
        var pause = Visible(device).OfType<ToggleSettingViewModel>().Single(t => t.Title == "Pause when taken off");
        Assert.True(pause.IsOn);

        pause.IsOn = false;

        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "F80101"));
        await device.DisposeAsync();
    });

    [Fact]
    public Task Speaker_CustomEqFollowsSoundMode() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("ULT FIELD 7", SimulatedProfiles.SpeakerGen2("ULT FIELD 7"));
        var device = await ConnectAsync(endpoint);

        var effect = Feature<SoundEffectViewModel>(device);
        var custom = Feature<CustomEqViewModel>(device);
        var lights = Feature<LightingViewModel>(device);
        Assert.Equal("ULT mode", effect.Title);
        Assert.Equal("ULT 1 · Deep bass", effect.Selected?.Label);
        Assert.False(custom.IsEnabled);
        Assert.Equal(["63", "160", "400", "1k", "3k", "6k", "16k"], custom.Bands.Select(b => b.Label));
        Assert.Equal(16, lights.Modes.Count);
        Assert.Equal("Rave", lights.SelectedMode?.Label);
        Assert.Contains(device.Sections, s => s.Section == FeatureSection.Lighting);

        effect.Selected = effect.Options.Single(o => o.Label == "Custom");
        await WaitUntil(() => custom.IsEnabled);

        lights.LightsOn = false;
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table2, "F80E00"));
        await device.DisposeAsync();
    });

    [Fact]
    public Task Earbuds_ShowEachBatteryAndBothTouchSensors() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WF-1000XM5", SimulatedProfiles.EarbudsGen2("WF-1000XM5"));
        var device = await ConnectAsync(endpoint);

        Assert.Equal(["Left", "Right", "Case"], device.Battery.Items.Select(i => i.Label));
        Assert.Equal(65, device.Battery.PrimaryLevel);
        var keys = Feature<KeyAssignmentViewModel>(device);
        Assert.Equal(["Left earbud", "Right earbud"], keys.Keys.Select(k => k.Label));
        Assert.Equal("Play, pause and skip", keys.Keys[1].Selected?.Label);
        Assert.True(Feature<NoiseControlViewModel>(device).HasAdaptation);
        Assert.Contains(Visible(device), f => f.Title == "Ear tip size");

        keys.Keys[0].Selected = keys.Keys[0].Options.Single(o => o.Code == 0x10);
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "F803021020"));
        await device.DisposeAsync();
    });

    [Fact]
    public Task Gen1Headphones_UseGeneration1Layouts() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WH-1000XM4", SimulatedProfiles.OverEarGen1("WH-1000XM4"));
        var device = await ConnectAsync(endpoint);

        Assert.Equal(70, device.Battery.PrimaryLevel);
        Assert.Equal("AAC", device.Codec);
        var noise = Feature<NoiseControlViewModel>(device);
        Assert.Equal(NoiseMode.NoiseCancelling, noise.Mode);
        Assert.Equal(6, Feature<EqualizerViewModel>(device).Bands.Count);
        var prompts = Visible(device).OfType<ToggleSettingViewModel>().Single(t => t.Title == "Voice prompts");
        Assert.True(prompts.IsOn);

        prompts.IsOn = false;
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table2, "48010100"));

        noise.SelectedMode = noise.Modes.Single(m => m.Mode == NoiseMode.Off);
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "6802000202010000"));
        await device.DisposeAsync();
    });

    [Fact]
    public Task PairedHosts_UnpairAsksThenRemovesTheHost() => SingleThreadContext.RunAsync(async () =>
    {
        var dialogs = new FakeDialogs(confirm: true);
        var endpoint = new SimulatedEndpoint("WH-1000XM5", SimulatedProfiles.OverEarGen2("WH-1000XM5"));
        var device = await ConnectAsync(endpoint, dialogs);
        var hosts = Feature<PairedHostsViewModel>(device);
        Assert.Equal(3, hosts.Hosts.Count);
        Assert.True(hosts.Hosts.Single(h => h.Name == "OPENSSC-PC").IsThisPc);
        Assert.True(hosts.Hosts.Single(h => h.Name == "Pixel 9").IsPlaying);

        await hosts.Hosts.Single(h => h.Name == "iPad").UnpairCommand.ExecuteAsync(null);

        await WaitUntil(() => hosts.Hosts.Count == 2);
        Assert.Single(dialogs.Asked);
        Assert.Null(hosts.Message);
        await device.DisposeAsync();
    });

    [Fact]
    public Task DeviceInfo_ListsEveryCapability() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WF-1000XM5", SimulatedProfiles.EarbudsGen2("WF-1000XM5"));
        var device = await ConnectAsync(endpoint);
        var info = Feature<DeviceInfoViewModel>(device);

        Assert.Equal(18, info.Capabilities.Count);
        Assert.All(info.Capabilities, c => Assert.True(c.IsSupported, $"{c.Code} {c.Name}"));
        Assert.Contains(info.Rows, r => r.Label == "Firmware" && r.Value == "4.0.2");
        await device.DisposeAsync();
    });

    [Fact]
    public Task ChannelDrop_ClearsCardsThenRestoresThem() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("ULT FIELD 7", SimulatedProfiles.SpeakerGen2("ULT FIELD 7"));
        var device = await ConnectAsync(endpoint);
        var sectionsWhenLost = -1;
        device.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DeviceViewModel.State) && device.IsFailed) sectionsWhenLost = device.Sections.Count;
        };

        endpoint.Device.CloseChannel();

        await WaitUntil(() => sectionsWhenLost >= 0);
        Assert.Equal(0, sectionsWhenLost);
        await WaitUntil(() => device.IsConnected && device.Sections.Count > 0);
        await device.DisposeAsync();
    });

    // ------------------------------------------------------------------ problems found on real devices

    [Fact]
    public Task Speaker_InputOffersOnlyTheSpeakersInputs() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("ULT FIELD 7", SimulatedProfiles.SpeakerGen2("ULT FIELD 7"));
        var device = await ConnectAsync(endpoint);
        var input = Visible(device).OfType<ChoiceSettingViewModel>().Single(c => c.Title == "Input");

        Assert.Equal(new byte[] { 0x02, 0x00, 0x01 }, input.Options.Select(o => o.Code));
        Assert.Equal("Bluetooth", input.Selected?.Label);
        await device.DisposeAsync();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Speaker_StaminaExplainsItselfBeforeTurningOn(bool confirm) => SingleThreadContext.RunAsync(async () =>
    {
        var dialogs = new FakeDialogs(confirm);
        var endpoint = new SimulatedEndpoint("ULT FIELD 7", SimulatedProfiles.SpeakerGen2("ULT FIELD 7"));
        var device = await ConnectAsync(endpoint, dialogs);
        var stamina = Visible(device).OfType<ToggleSettingViewModel>().Single(t => t.Title == "STAMINA mode");
        Assert.Contains("ULT", stamina.Description);
        Assert.False(stamina.IsOn);

        stamina.IsOn = true;

        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, confirm ? "98008401" : "98008400"));
        Assert.Equal("Turn on STAMINA mode?", Assert.Single(dialogs.Asked));
        Assert.Contains("lighting effects", Assert.Single(dialogs.Messages));
        // Confirmed: the speaker turns it on. Declined: the switch goes back to what the speaker kept.
        await WaitUntil(() => stamina.IsOn == confirm);
        await device.DisposeAsync();
    });

    [Fact]
    public Task Speaker_DjPadSendsOneTouchPerClick() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("ULT FIELD 7", SimulatedProfiles.SpeakerGen2("ULT FIELD 7"));
        var device = await ConnectAsync(endpoint);
        var dj = Feature<DjEffectViewModel>(device);
        Assert.True(dj.IsAvailable);
        Assert.Equal(new byte[] { 0x00, 0x01, 0x02, 0x0B, 0x03, 0x04 }, dj.Effects.Select(e => e.Code));
        Assert.False(dj.HasEffect);

        dj.PadPressed(0, 0); // ignored while no effect is chosen
        dj.SelectedEffect = dj.Effects.Single(e => e.Label == "Isolator");
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table2, "780001070A0A0A0A0A0A0A"));
        Assert.True(dj.HasEffect);

        // A click: touch down where pressed, lift at the same point, and nothing in between.
        dj.PadPressed(0, 0);
        dj.PadPressed(0.5, 0.5); // a second press while held is ignored
        dj.PadReleased();
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table2, "7C000000FF") && Sent(endpoint.Device, ControlTable.Table2, "7C000100FF"));
        lock (endpoint.Device.Received)
        {
            Assert.Equal(2, endpoint.Device.Received.Count(m => m.Id == 0x7C));
            Assert.DoesNotContain(endpoint.Device.Received, m => m.Id == 0x7C && m[2] == 0x02);
        }
        await device.DisposeAsync();
    });

    [Fact]
    public Task Gen1_SpeakToChatStaysOnAfterThePreviewNotification() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WH-1000XM4", SimulatedProfiles.OverEarGen1("WH-1000XM4"));
        var device = await ConnectAsync(endpoint);
        var chat = Feature<ConversationDetectionViewModel>(device);
        Assert.Equal("Speak-to-Chat", chat.Title);
        Assert.False(chat.IsOn);
        Assert.True(chat.HasDetails);

        chat.IsOn = true;
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "F8050101"));
        await Task.Delay(300); // both notifications (on/off, then preview) have arrived
        Assert.True(chat.IsOn);

        chat.IsOn = false;
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "F8050100"));
        await Task.Delay(300);
        Assert.False(chat.IsOn);

        chat.SelectedSensitivity = chat.Sensitivities.Single(s => s.Code == 0x02);
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "FC0500020101"));
        await device.DisposeAsync();
    });

    [Fact]
    public Task Gen1_NcOptimizerStartsAndReportsPressure() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WH-1000XM4", SimulatedProfiles.OverEarGen1("WH-1000XM4"));
        var device = await ConnectAsync(endpoint);
        var optimiser = Feature<NcOptimizerViewModel>(device);
        Assert.True(optimiser.IsIdle);
        Assert.False(optimiser.IsExperimental);

        optimiser.StartCommand.Execute(null);

        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "84010001"));
        await WaitUntil(() => optimiser.ResultText == "Air pressure 0.9 atm" && optimiser.IsIdle);
        await device.DisposeAsync();
    });

    [Fact]
    public Task Gen1_NamedSettingsAndMultipointConfirmation() => SingleThreadContext.RunAsync(async () =>
    {
        var dialogs = new FakeDialogs(confirm: true);
        var endpoint = new SimulatedEndpoint("WH-1000XM4", SimulatedProfiles.OverEarGen1("WH-1000XM4"));
        var device = await ConnectAsync(endpoint, dialogs);
        var settings = device.Sections.SelectMany(s => s.Features).OfType<GeneralSettingViewModel>().ToList();

        var touch = settings.Single(s => s.Title == "Touch controls");
        Assert.Contains("right earcup", touch.Description);
        Assert.True(touch.IsOn);
        var multipoint = settings.Single(s => s.Title == "Multipoint");
        Assert.Contains("two devices", multipoint.Description);
        Assert.False(multipoint.IsOn);

        multipoint.IsOn = true;
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "D8D20101"));
        await WaitUntil(() => Sent(endpoint.Device, ControlTable.Table1, "98010601"));
        Assert.Equal("Turn on multipoint?", Assert.Single(dialogs.Asked));
        await Task.Delay(200);
        Assert.True(multipoint.IsOn);
        await device.DisposeAsync();
    });

    [Fact]
    public Task Gen1_UpscalingIsNamedForTheDseeVersion() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("WH-1000XM4", SimulatedProfiles.OverEarGen1("WH-1000XM4"));
        var device = await ConnectAsync(endpoint);

        Assert.Contains(Visible(device), f => f is ToggleSettingViewModel { Title: "DSEE Extreme" });
        Assert.DoesNotContain(Visible(device), f => f.Title.Contains("Upscaling", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("DSEE Extreme active", device.UpscalingText);
        await device.DisposeAsync();
    });

    [Theory]
    [InlineData("ULT FIELD 7")]
    [InlineData("WH-1000XM4")]
    public Task DeviceInfo_PlumbingAndFirmwareUpdatesArentCountedAsMissing(string model) => SingleThreadContext.RunAsync(async () =>
    {
        var simulated = model == "ULT FIELD 7" ? SimulatedProfiles.SpeakerGen2(model) : SimulatedProfiles.OverEarGen1(model);
        var device = await ConnectAsync(new SimulatedEndpoint(model, simulated));
        var info = Feature<DeviceInfoViewModel>(device);

        Assert.Contains(info.Capabilities, c => c.Support == CapabilitySupport.Automatic);
        Assert.Contains(info.Capabilities, c => c.Support == CapabilitySupport.SonyAppOnly);
        Assert.DoesNotContain(info.Capabilities, c => c.Support == CapabilitySupport.NotSupported);
        await device.DisposeAsync();
    });
}
