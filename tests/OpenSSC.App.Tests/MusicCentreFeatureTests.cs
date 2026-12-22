using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.Simulation;
using OpenSSC.ViewModels;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.MusicCentre;
using static OpenSSC.AppTests.TestSupport;

namespace OpenSSC.AppTests;

/// <summary>Cards built from the settings a Music Centre device describes.</summary>
public class MusicCentreFeatureTests
{
    private static DeviceControlViewModel Row(DeviceViewModel device, string card, string row) =>
        device.Sections.SelectMany(s => s.Features).OfType<DeviceControlGroupViewModel>().Single(c => c.Title == card)
            .Rows.Single(r => r.Title == row);

    private static bool Sent(SimulatedDevice device, string hex)
    {
        lock (device.ReceivedFrames) return device.ReceivedFrames.Any(f => Convert.ToHexString(f.Payload) == hex);
    }

    [Fact]
    public Task Soundbar_ShowsCardsOnTheRightTabs() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("HT-MT300", SimulatedMusicCentre.TandemSoundbar());
        await using var device = await ConnectAsync(endpoint);

        Assert.Equal([FeatureSection.Sound, FeatureSection.Power, FeatureSection.System], device.Sections.Select(s => s.Section));
        Assert.Equal(["Volume", "Input source", "Sound field", "Night mode", "Voice", "Speaker set-up"],
            device.Sections[0].Features.Where(f => f.IsAvailable).Select(f => f.Title));
        Assert.All(device.Sections[0].Features, f => Assert.True(f.IsExperimental));
        Assert.Equal("1.23", device.FirmwareVersion);
        Assert.False(device.Battery.HasReading);
    });

    [Fact]
    public Task Soundbar_EditorsReadAndWrite() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("HT-MT300", SimulatedMusicCentre.TandemSoundbar());
        await using var device = await ConnectAsync(endpoint);

        var volume = Row(device, "Volume", "Volume");
        Assert.Equal((18, "18"), (volume.Number, volume.NumberText));
        volume.Number = 25;
        await WaitUntil(() => Sent(endpoint.Device, "93010219"));

        var field = Row(device, "Sound field", "Sound field");
        Assert.Equal("Auto sound", field.Selected?.Label);
        field.Selected = field.Options.Single(o => o.Label == "Cinema");
        await WaitUntil(() => Sent(endpoint.Device, "931201030000"));

        var night = Row(device, "Night mode", "Night mode");
        Assert.False(night.IsOn);
        night.IsOn = true;
        await WaitUntil(() => Sent(endpoint.Device, "932001FFFF010101"));

        await Task.Delay(300);
        Assert.Equal((25, "Cinema", true), (volume.Number, field.Selected?.Label, night.IsOn));

        // Showing what the device reports must not write it back.
        int writes = Writes();
        endpoint.Device.SendFrame(0x00, [0x94, 0x01, 40]);
        await WaitUntil(() => volume.Number == 40);
        await Task.Delay(400);
        Assert.Equal(writes, Writes());

        int Writes()
        {
            lock (endpoint.Device.ReceivedFrames) return endpoint.Device.ReceivedFrames.Count(f => f.Payload[0] is 0x93 or 0xF4 or 0x30);
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task LeavingBluetooth_AsksFirst(bool confirm) => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("HT-MT300", SimulatedMusicCentre.TandemSoundbar());
        var dialogs = new FakeDialogs(confirm);
        await using var device = await ConnectAsync(endpoint, dialogs);
        var source = Row(device, "Input source", "Input source");

        source.Selected = source.Options.Single(o => o.Label == "Bluetooth");
        await Task.Delay(400);
        Assert.Empty(dialogs.Asked);

        source.Selected = source.Options.Single(o => o.Label == "TV");
        await Task.Delay(400);
        Assert.Single(dialogs.Asked);
        Assert.Equal(confirm ? "TV" : "Bluetooth", source.Selected?.Label);
    });

    [Fact]
    public Task Soundbar_StartingOver_RebuildsTheCards() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("HT-MT300", SimulatedMusicCentre.TandemSoundbar());
        await using var device = await ConnectAsync(endpoint);
        var before = Row(device, "Volume", "Volume");

        endpoint.Device.Opened!();
        await WaitUntil(() => device.Sections.Count > 0 && !device.IsLoadingFeatures && !ReferenceEquals(Row(device, "Volume", "Volume"), before));

        Assert.True(device.IsConnected);
        Assert.Equal(18, Row(device, "Volume", "Volume").Number);
    });

    [Fact]
    public Task QuietRadio_IsNeededOnlyWhileAMusicCentreDeviceIsConnected() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("HT-MT300", SimulatedMusicCentre.TandemSoundbar());
        await using var soundbar = await ConnectAsync(endpoint);
        Assert.True(soundbar.NeedsQuietRadio);
        endpoint.SetConnected(false);
        await WaitUntil(() => !soundbar.IsConnected);
        Assert.False(soundbar.NeedsQuietRadio);

        await using var headphones = await ConnectAsync((SimulatedEndpoint)SimulatedProfiles.DemoEndpoints().First());
        Assert.False(headphones.NeedsQuietRadio);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TurningOff_AsksFirst(bool confirm) => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("SRS-MC1", SimulatedMusicCentre.Mc1Speaker());
        var dialogs = new FakeDialogs(confirm);
        await using var device = await ConnectAsync(endpoint, dialogs);
        Assert.Equal(80, device.Battery.PrimaryLevel);

        Row(device, "Power", "Turn off").RunCommand.Execute(null);
        await Task.Delay(300);

        Assert.Single(dialogs.Asked);
        Assert.Equal(confirm, Sent(endpoint.Device, "C8C0"));
    });

    [Fact]
    public Task Equaliser_WritesEveryBandAfterDragging() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("GTK-XB90", SimulatedMusicCentre.TandemAudioSystem());
        await using var device = await ConnectAsync(endpoint);

        var eq = Row(device, "Equaliser", "Equaliser");
        Assert.Equal("Rock", eq.Selected?.Label);
        Assert.Equal(["100", "330", "1k"], eq.BandSliders.Take(3).Select(b => b.Label));
        eq.BandSliders[0].Value = 5;
        eq.BandSliders[4].Value = 1;
        await WaitUntil(() => Sent(endpoint.Device, "93100202100A010B0206030804060507"));
        Assert.Equal((ControlKind.Stepper, "10"), (Row(device, "Volume", "Volume").Control.Kind, Row(device, "Volume", "Volume").NumberText));
    });
}
