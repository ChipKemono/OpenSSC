using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Mc1;
using OpenSSC.Core.MusicCentre.Tandem;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;
using OpenSSC.Core.Transport;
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

        await using var headphones = await ConnectAsync((SimulatedEndpoint)SimulatedProfiles.DemoEndpoints()[0]);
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

    // ------------------------------------------------------------------ changes the device doesn't confirm, or gets too fast

    /// <summary>A link that loses what the host sends while <see cref="IsLosing"/> is set, so nothing is acknowledged.</summary>
    private sealed class LossyLink(IByteTransport inner) : IByteTransport
    {
        public bool IsLosing { get; set; }

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

        public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken) =>
            IsLosing ? ValueTask.CompletedTask : inner.WriteAsync(data, cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    /// <summary>One card on a session whose link can lose messages.</summary>
    private static async Task<DeviceControlGroupViewModel> CardAsync(MusicCentreSession session, string title)
    {
        await session.InitializeAsync(TestContext.Current.CancellationToken);
        await session.RefreshAsync(TestContext.Current.CancellationToken);
        await WaitUntil(() => session.Controls.Where(c => c.Group == title && c.Kind != ControlKind.Action).All(c => session.StateOf(c.Key) is not null));
        var context = new FakeChannel(ProtocolGeneration.Gen1).Context();
        return DeviceControlGroupViewModel.Create(context, session, session.Controls).Single(c => c.Title == title);
    }

    private static readonly SessionOptions Quick = new() { SettleDelay = TimeSpan.Zero, AckTimeout = TimeSpan.FromMilliseconds(30) };

    [Fact]
    public Task AChangeWithoutAnAnswer_IsSaidOnTheCard() => SingleThreadContext.RunAsync(async () =>
    {
        var link = new LossyLink(SimulatedMusicCentre.TandemSoundbar().Connect());
        await using var session = new TandemSession(link, "test", Quick);
        using var card = await CardAsync(session, "Night mode");
        var night = card.Rows[0];

        link.IsLosing = true;
        night.IsOn = true;
        await WaitUntil(() => card.Problem is not null);
        Assert.Equal("Test device didn't answer. The change may not have been made.", card.DisplayDescription);
        Assert.False(night.IsOn); // what the device last reported

        link.IsLosing = false;
        night.IsOn = true;
        await WaitUntil(() => card.Problem is null);
        Assert.True(night.IsOn);
    });

    [Fact]
    public Task FastPresses_DoNotPileUp() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("GTK-XB90", SimulatedMusicCentre.TandemAudioSystem());
        await using var device = await ConnectAsync(endpoint);
        var volume = Row(device, "Volume", "Volume");
        int before = Queries();

        endpoint.Device.Silent = true;
        for (int i = 0; i < 10; i++) volume.IncreaseCommand.Execute(null);
        Assert.True(volume.IncreaseCommand.CanExecute(null)); // a disabled button would lose the focus
        endpoint.Device.Silent = false;
        await WaitUntil(() => Queries() >= before + 3);
        await Task.Delay(500);
        Assert.Equal(before + 3, Queries()); // the volume is read once after each step

        volume.IncreaseCommand.Execute(null);
        await WaitUntil(() => Queries() == before + 4);

        int Queries()
        {
            lock (endpoint.Device.ReceivedFrames) return endpoint.Device.ReceivedFrames.Count(f => Convert.ToHexString(f.Payload) == "9101");
        }
    });

    [Fact]
    public Task AnActionThatIsRunning_IsNotStartedAgain() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("SRS-MC1", SimulatedMusicCentre.Mc1Speaker());
        var dialogs = new FakeDialogs();
        await using var device = await ConnectAsync(endpoint, dialogs);
        var forget = Row(device, "System", "Forget paired devices");
        endpoint.Device.Silent = true;
        for (int i = 0; i < 5; i++) forget.RunCommand.Execute(null);
        endpoint.Device.Silent = false;
        await WaitUntil(() => Sent(endpoint.Device, "38390024"));
        Assert.Single(dialogs.Asked);
    });

    // ------------------------------------------------------------------ text

    [Fact]
    public Task AText_IsKeptUntilItIsSavedOrDropped() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("SRS-MC1", SimulatedMusicCentre.Mc1Speaker());
        await using var device = await ConnectAsync(endpoint);
        var name = Row(device, "System", "Device name");
        Assert.Equal("Kitchen", name.Text);

        // The device reports another name while the user is typing.
        name.Text = "Livi";
        Report("Hall");
        await Task.Delay(200);
        Assert.Equal("Livi", name.Text);
        name.RestoreTextCommand.Execute(null);
        Assert.Equal("Hall", name.Text);

        // Without unsaved text it is shown.
        Report("Attic");
        await WaitUntil(() => name.Text == "Attic");

        name.Text = "Study";
        name.ApplyTextCommand.Execute(null);
        name.ApplyTextCommand.Execute(null); // a key that repeats
        await WaitUntil(() => Sent(endpoint.Device, "38310021010553" + "74756479"));
        await Task.Delay(300);
        Report("Loft");
        await WaitUntil(() => name.Text == "Loft"); // it was saved, so nothing is in the way
        lock (endpoint.Device.ReceivedFrames) Assert.Single(endpoint.Device.ReceivedFrames, f => f.Payload[0] == 0x38);

        void Report(string text) =>
            endpoint.Device.SendFrame(0x02, [0x39, 0x31, 0x00, 0x21, 0x01, (byte)text.Length, .. System.Text.Encoding.ASCII.GetBytes(text)]);
    });

    [Fact]
    public Task ATextThatWasNotSaved_Stays() => SingleThreadContext.RunAsync(async () =>
    {
        var link = new LossyLink(SimulatedMusicCentre.Mc1Speaker().Connect());
        await using var session = new Mc1Session(link, "test", Quick);
        using var card = await CardAsync(session, "System");
        var name = card.Rows.Single(r => r.Title == "Device name");
        link.IsLosing = true;
        name.Text = "Study";
        name.ApplyTextCommand.Execute(null);
        await WaitUntil(() => card.Problem is not null);
        Assert.Equal("Study", name.Text);

        link.IsLosing = false;
        name.ApplyTextCommand.Execute(null); // and can be saved again
        await WaitUntil(() => card.Problem is null);
        Assert.Equal("Study", session.StateOf(name.Key)?.Text);
    });

    /// <summary>The device takes 32 bytes; an é is two.</summary>
    [Theory]
    [InlineData('e', 32, false)]
    [InlineData('e', 33, true)]
    [InlineData('é', 16, false)]
    [InlineData('é', 17, true)]
    public Task AText_IsRefusedWhenItIsTooLong(char letter, int count, bool isTooLong) => SingleThreadContext.RunAsync(async () =>
    {
        await using var device = await ConnectAsync(new SimulatedEndpoint("SRS-MC1", SimulatedMusicCentre.Mc1Speaker()));
        var name = Row(device, "System", "Device name");
        name.Text = new string(letter, count);
        Assert.Equal((isTooLong, !isTooLong), (name.IsTextTooLong, name.ApplyTextCommand.CanExecute(null)));
    });
}
