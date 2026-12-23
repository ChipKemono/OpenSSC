using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Services;
using OpenSSC.Testing;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.Controls;
using OpenSSC.ViewModels.Features.General;
using OpenSSC.ViewModels.Features.Generic;
using OpenSSC.ViewModels.Features.NoiseControl;
using OpenSSC.ViewModels.Features.Sound;

namespace OpenSSC.AppTests;

/// <summary>Single cards against a channel that records what they send, on a manual clock.</summary>
public class FeatureCardTests
{
    private const ControlTable T1 = ControlTable.Table1, T2 = ControlTable.Table2;

    private sealed class FakeChannel(ProtocolGeneration generation, params Capability[] capabilities) : IDeviceChannel
    {
        public ProtocolGeneration Generation { get; } = generation;
        public CapabilitySet Capabilities { get; } = new(capabilities, isKnown: true);
        public bool Acknowledges { get; set; } = true;
        public List<string> Sent { get; } = [];

        public Task<bool> SendAsync(ControlTable table, byte[] payload, CancellationToken cancellationToken = default)
        {
            Sent.Add(Convert.ToHexString(payload));
            return Task.FromResult(Acknowledges);
        }

        public Task<ProtocolMessage?> RequestAsync(ControlTable table, byte[] payload, Func<ProtocolMessage, bool> isReply,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) => Task.FromResult<ProtocolMessage?>(null);
    }

    private readonly ManualClock _clock = new();

    private FeatureContext Context(FakeChannel channel, CancellationToken? sessionEnded = null) =>
        new(channel, new DeviceIdentity("Test", "1.0", null, null), null, "Test device", new FakeDialogs(), _ => { }, null, _clock, sessionEnded ?? TestContext.Current.CancellationToken);

    private static FakeChannel Gen2(params byte[] table1) => new(ProtocolGeneration.Gen2, table1.Select(id => new Capability(T1, id, null)).ToArray());

    private static void Receive(FeatureViewModel card, string payload, ControlTable table = T1) =>
        card.Receive(new ProtocolMessage(table, Convert.FromHexString(payload)));

    // ------------------------------------------------------------------ changes the device never confirms

    [Fact]
    public void UnacknowledgedChange_IsReadBackAndSaysSo()
    {
        var channel = Gen2(0xF1);
        var definition = SettingDefinitions.All.First(d => d is { Generation: ProtocolGeneration.Gen2, IsToggle: true } && d.Capabilities.Contains((byte)0xF1));
        var card = new ToggleSettingViewModel(Context(channel), definition);
        string query = Convert.ToHexString(card.InitialQueries().Last().Payload);
        string description = card.DisplayDescription!;
        Receive(card, "F70101"); // off
        Assert.False(card.IsOn);

        channel.Acknowledges = false;
        card.IsOn = true;
        Assert.Equal("F80100", channel.Sent[0]);
        Assert.Contains("Test device didn't answer", card.DisplayDescription);
        Assert.Equal(2, channel.Sent.Count); // the device is as good as gone: no more questions than one

        channel.Acknowledges = true;
        channel.Sent.Clear();
        Receive(card, "F70101"); // what the device kept
        Assert.False(card.IsOn);
        Assert.Empty(channel.Sent);

        card.IsOn = true;
        Assert.Equal(description, card.DisplayDescription);
        Assert.DoesNotContain(query, channel.Sent);
    }

    [Fact]
    public void UnacknowledgedChange_AfterTheSessionEnded_IsLeftAlone()
    {
        using var session = new CancellationTokenSource();
        var channel = Gen2(0x23);
        var card = new ChoiceSettingViewModel(Context(channel, session.Token), SettingDefinitions.All.First(d => d is { Generation: ProtocolGeneration.Gen2, IsToggle: false }));
        channel.Acknowledges = false;
        var a = card.Definition.Address;
        card.Receive(new ProtocolMessage(a.Table, a.Build(Operation.ParameterReply, card.Options[0].Code, 0x00, 0x00)));
        session.Cancel();
        card.Selected = card.Options[1];
        Assert.Single(channel.Sent);
        Assert.Null(card.Problem);
    }

    // ------------------------------------------------------------------ reports that arrive while a slider moves

    public static TheoryData<string> Sliders => ["volume", "own voice", "bass", "custom equaliser", "equaliser", "ambient sound"];

    [Theory]
    [MemberData(nameof(Sliders))]
    public void ReportWhileASliderMoves_DoesNotUndoTheEdit(string slider)
    {
        var (channel, card, first, report, edit, value, write) = slider switch
        {
            "volume" => Case(Gen2(0xA1), c => new PlaybackViewModel(c), "A72012", "A92014", v => v.Volume = 9, v => v.Volume, "A82009"),
            "own voice" => Case(Gen2(0xF8), c => new CallSettingsViewModel(c), "F7080105", "F9080107", v => v.OwnVoiceLevel = 3, v => v.OwnVoiceLevel, "F8080305"),
            "bass" => Case(Gen2(0x51), c => new BassLevelViewModel(c), "570102", "590104", v => v.Level = -3, v => v.Level, "5801FD"),
            "custom equaliser" => Case(Gen2(0x55), c => new CustomEqViewModel(c), "5731020A0A", "5931020B0B", v => v.Bands[0].Value = 5, v => v.Bands[0].Value, "5831020F0A"),
            "equaliser" => Case(Gen2(0x50), c => new EqualizerViewModel(c), "5700A0050A0A0A0A0A", "590010050B0B0B0B0B", v => v.Bands[0].Value = 5, v => v.Bands[0].Value, "5800A0050F0A0A0A0A"),
            _ => Case(Gen2(0x6B), c => new NoiseControlViewModel(c), "67170101010" + "00A", "69170101010" + "00C", v => v.AmbientLevel = 4, v => v.AmbientLevel, "68170101010" + "004"),
        };
        Receive(card, first);
        edit();
        int edited = value();

        Receive(card, report); // a button on the device, or its answer to the change before
        Assert.Equal(edited, value());
        Assert.Empty(channel.Sent);
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(write, Assert.Single(channel.Sent));
        Assert.Equal(edited, value());

        Receive(card, report); // nothing pending any more: the device has the last word
        Assert.NotEqual(edited, value());
    }

    private (FakeChannel, FeatureViewModel, string, string, Action, Func<int>, string) Case<T>(FakeChannel channel, Func<FeatureContext, T> create,
        string first, string report, Action<T> edit, Func<T, int> value, string write) where T : FeatureViewModel
    {
        var card = create(Context(channel));
        return (channel, card, first, report, () => edit(card), () => value(card), write);
    }

    [Fact]
    public void PresetPickedRightAfterMovingABand_KeepsTheBandInTheUsersCurve()
    {
        var channel = Gen2(0x50);
        var card = new EqualizerViewModel(Context(channel));
        Receive(card, "5700A0050A0A0A0A0A");
        card.Bands[1].Value = 3;

        card.SelectedPreset = card.Presets.First(p => p.Code == 0x10);
        _clock.Advance(TimeSpan.FromSeconds(1));

        // Not written into the built-in preset, and not after it was chosen.
        Assert.Equal(["5800A0050A0D0A0A0A", "58001000", "5600"], channel.Sent);
    }

    // ------------------------------------------------------------------ the rest

    [Fact]
    public void KeysThatCannotChange_AreDisabledFromTheStart()
    {
        var card = new KeyAssignmentViewModel(Context(Gen2(0xF3)));
        Receive(card, "F3030001"); // status first, in the order of the queries
        Receive(card, "F703020020");
        Assert.Equal([true, false], card.Keys.Select(k => k.IsEnabled));
        Receive(card, "F5030100");
        Assert.Equal([false, true], card.Keys.Select(k => k.IsEnabled));
    }

    /// <summary>
    /// Capabilities without a card of their own: the page header has the codec, upscaling and batteries,
    /// the information card has the firmware version (0x1B), and alerts (0x90 to 0x94) are dialogs.
    /// </summary>
    private static bool IsShownElsewhere(ProtocolGeneration generation, ControlTable table, byte id) => table == T1 &&
        (generation == ProtocolGeneration.Gen2
            ? id is 0x12 or 0x13 or 0x1B or (>= 0x20 and <= 0x22) or (>= 0x28 and <= 0x2A) or (>= 0x90 and <= 0x94)
            : id is 0x11 or 0x12 or 0x13 or 0x15 or 0x18);

    [Theory]
    [InlineData(ProtocolGeneration.Gen1, T1)]
    [InlineData(ProtocolGeneration.Gen2, T1)]
    [InlineData(ProtocolGeneration.Gen2, T2)]
    public void InformationCardCallsACapabilitySupported_ExactlyWhenItHasACard(ProtocolGeneration generation, ControlTable table)
    {
        string[] Cards(params Capability[] capabilities) =>
            FeatureCatalog.Create(Context(new FakeChannel(generation, capabilities)), new AppSettings(), new DeviceDetails(null, null, null))
                .Select(f => $"{f.GetType().Name} {f.Title}").ToArray();
        var always = Cards();
        var wrong = Enumerable.Range(0, 256).Select(i => (byte)i)
            .Where(id => FeatureCatalog.IsHandled(generation, table, id) !=
                         (IsShownElsewhere(generation, table, id) || Cards(new Capability(table, id, null)).Length > always.Length))
            .Select(id => $"0x{id:X2} {(FeatureCatalog.IsHandled(generation, table, id) ? "has no card" : "has a card")}");
        Assert.Equal("", string.Join(", ", wrong));
    }

    [Fact]
    public async Task Optimiser_StartsOnceHoweverOftenItIsPressed()
    {
        var channel = new AppTests.FakeChannel(ProtocolGeneration.Gen2, 0x80);
        var acknowledged = new TaskCompletionSource<bool>();
        channel.Acknowledge = () => acknowledged.Task;
        using var card = new NcOptimizerViewModel(channel.Context());
        var first = card.StartCommand.ExecuteAsync(null);
        for (int i = 0; i < 3; i++) card.StartCommand.Execute(null);
        Assert.Equal(["84000" + "1"], channel.Sent);
        acknowledged.SetResult(true);
        await first;
        await card.StartCommand.ExecuteAsync(null);
        Assert.Equal(2, channel.Sent.Count);
    }
}
