using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;
using OpenSSC.ViewModels;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.Connections;
using OpenSSC.ViewModels.Features.General;
using OpenSSC.ViewModels.Features.Generic;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>From the capabilities a device declares (spec §5.1) to the cards it gets.</summary>
public class FeatureCatalogTests
{
    private static ControlTable Table(int number) => number == 1 ? ControlTable.Table1 : ControlTable.Table2;

    /// <summary>"Card" for a card of its own kind, "Card: title" for one from the definition table.</summary>
    private static string Describe(FeatureViewModel card) => card switch
    {
        GenericSettingViewModel => card.Title,
        GeneralSettingViewModel => $"GeneralSetting {CardBench.Queries(card)[0][^2..]}",
        _ => card.GetType().Name[..^"ViewModel".Length],
    };

    private static string Describe(IEnumerable<FeatureViewModel> cards) => string.Join(", ", cards.Select(Describe));

    /// <summary>The simulated devices, with the list each declares and its cards in the order they are shown.</summary>
    public static TheoryData<string, int, string, string> Profiles => new()
    {
        {
            "WH-1000XM5", 2, "T1 12 13 20 23 25 50 6B A1 D1 E1 E2 F1 F2 F3 F4 F9, T2 31 32 40 47",
            "Equalizer, NoiseControl, ConversationDetection, KeyAssignment, Playback, PairedHosts, AutoPowerOff, GeneralSetting D1, " +
            "DSEE Extreme, Pause when taken off, Voice assistant, Keep sound on the playing device, Bluetooth connection quality, " +
            "Voice prompts, Power on and off sound, FastPairCard, PowerActions, DeviceInfo"
        },
        {
            "WF-1000XM5", 2, "T1 12 21 22 24 50 6D B0 E1 F4 F5 F7 F8 FA FC F3, T2 32 40 46",
            "Equalizer, NoiseControl, ConversationDetection, KeyAssignment, CallSettings, PairedHosts, AutoPowerOff, " +
            "Spatial sound, Voice assistant, Wake word, Automatic volume, Ear tip material, Ear tip size, Bluetooth connection quality, " +
            "Voice prompts, Spoken battery level, FastPairCard, DeviceInfo"
        },
        {
            "ULT FIELD 7", 2, "T1 10 12 20 23 27 2C 2E 38 54 55 83 E1, T2 31 32 70 FA FC",
            "SoundEffect, CustomEq, Lighting, DjEffect, PairedHosts, Sound field optimisation, Keep sound on the playing device, Input, " +
            "Bluetooth connection quality, Battery care, STAMINA mode, FastPairCard, PowerActions, DeviceInfo"
        },
        {
            "WH-1000XM4", 1, "T1 11 12 13 14 21 22 30 38 39 51 62 81 C1 D1 D2 E1 E2 F3 F4 F5 F6",
            "Equalizer, NoiseControl, NcOptimizer, ConversationDetection, KeyAssignment, PairedHosts, AutoPowerOff, GeneralSetting D1, " +
            "GeneralSetting D2, DSEE Extreme, Pause when taken off, Bluetooth connection quality, Voice prompts, FastPairCard, PowerActions, DeviceInfo"
        },
    };

    [Theory, MemberData(nameof(Profiles))]
    public void EachKindOfDeviceGetsItsCards(string model, int generation, string capabilities, string cards)
    {
        var simulated = generation == 1 ? SimulatedProfiles.OverEarGen1(model)
            : model.StartsWith("WH", StringComparison.Ordinal) ? SimulatedProfiles.OverEarGen2(model)
            : model.StartsWith("WF", StringComparison.Ordinal) ? SimulatedProfiles.EarbudsGen2(model)
            : SimulatedProfiles.SpeakerGen2(model);
        var declared = from table in new[] { ControlTable.Table1, ControlTable.Table2 }
                       let reply = simulated.StoredReply(table, 0x06, 0x00)
                       where reply is not null
                       from c in CapabilityParser.Parse(new ProtocolMessage(table, reply), simulated.Generation)
                       select $"{c.Table} {c.Id:X2}";
        var bench = new CardBench(generation, capabilities, model);
        Assert.Equal(bench.Context.Capabilities.All.Select(c => $"{c.Table} {c.Id:X2}"), declared);

        Assert.Equal(cards, Describe(bench.Cards));
        Assert.Equal(["FastPairCard", "DeviceInfo"], bench.Cards.Where(c => c.IsAvailable && Describe(c) != "PowerActions").Select(Describe)); // the rest wait for an answer
    }

    [Theory] // a list that names nothing OpenSSC knows, or nothing at all
    [InlineData(1, "")]
    [InlineData(2, "")]
    [InlineData(1, "T1 14 17 23 30 92 B1 C1")]
    [InlineData(2, "T1 10 11 59 72 95, T2 21 50 72 F0")]
    public void ADeviceWithoutKnownCapabilitiesGetsNoControls(int generation, string capabilities) =>
        Assert.Equal("FastPairCard, DeviceInfo", Describe(new CardBench(generation, capabilities).Cards));

    /// <summary>
    /// Characterisation: records which cards are tried when the device gives no list (S6). PROTOCOLS.md
    /// says "every feature"; bass level, the optimiser, playback, power off, USB port and the settings
    /// the device describes are left out.
    /// </summary>
    [Theory]
    [InlineData(2,
        "SoundEffect, Equalizer, CustomEq, NoiseControl, ConversationDetection, KeyAssignment, CallSettings, Lighting, DjEffect, PairedHosts, AutoPowerOff, " +
        "DSEE upscaling, Spatial sound, Sound field optimisation, Sound leakage reduction, TV audio clarity, TV audio sync, Button sound effect, " +
        "Adjust noise control by activity, Adaptive control, Pause when taken off, Start playback automatically, Voice assistant, Wake word, Head gestures, " +
        "Automatic volume, Vibration, Microphone control, Ear tip material, Ear tip size, Default light colour, Keep sound on the playing device, Music hand-over, " +
        "Switch to the playing device, Input, Bluetooth connection quality, Audio connection, LE Audio mode, Bluetooth LE connection, Battery care, Power saving, " +
        "Extended battery life, Auto standby, Connect from standby, Touch panel light, Voice prompts, Voice prompt language, Spoken battery level, " +
        "Power on and off sound, Effect beeps, FastPairCard, DeviceInfo")]
    [InlineData(1,
        "Equalizer, NoiseControl, ConversationDetection, KeyAssignment, PairedHosts, AutoPowerOff, DSEE upscaling, Virtual venue, Sound position, " +
        "Pause when taken off, Vibration, Bluetooth connection quality, Power saving, Voice prompts, FastPairCard, DeviceInfo")]
    public void WithoutAListMostFeaturesAreTried(int generation, string cards) =>
        Assert.Equal(cards.Split(", ").Order(), new CardBench(generation, null).Cards.Select(Describe).Order());

    /// <summary>Capabilities shown in the page header or answered with a question, not with a card.</summary>
    private static bool HasNoCardOfItsOwn(int generation, int table, int id) => (generation, table) switch
    {
        (2, 1) => id is 0x12 or 0x13 or 0x1B or >= 0x90 and <= 0x94, // codec, upscaling, firmware version, alerts (spec §5.1)
        (1, 1) => id is 0x12 or 0x13,
        _ => false,
    };

    /// <summary>Known disagreements, left out so that the rest can be checked. Remove a line when it is fixed.</summary>
    private static bool IsKnownDisagreement(int generation, int table, int id) =>
        (generation, table, id) == (1, 1, 0xD4) || // makes a card, but isn't listed as handled
        (generation, table) == (1, 2);             // generation 1 has no table-2 list, yet its IDs count as handled there

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(2, 2)]
    public void IsHandled_AgreesWithTheCardsForEveryCapability(int generation, int table)
    {
        var wrong = new List<string>();
        for (int id = 0; id <= 0xFF; id++)
        {
            if (IsKnownDisagreement(generation, table, id)) continue;
            var bench = new CardBench(generation, $"T{table} {id:X2}");
            bool isUsed = bench.Cards.Any(c => c is not (FastPairCardViewModel or DeviceInfoViewModel)) ||
                          BatteryViewModel.Queries(bench.Context).Any() || HasNoCardOfItsOwn(generation, table, id);
            bool isHandled = FeatureCatalog.IsHandled((ProtocolGeneration)generation, Table(table), (byte)id);
            if (isUsed != isHandled) wrong.Add($"{id:X2}: handled {isHandled}, cards {Describe(bench.Cards)}");
        }
        Assert.Empty(wrong);
    }

    [Theory]
    [InlineData(2, 1, 0x6B, CapabilitySupport.Supported)]
    [InlineData(2, 1, 0x34, CapabilitySupport.SonyAppOnly)] // firmware updates
    [InlineData(1, 1, 0x30, CapabilitySupport.SonyAppOnly)]
    [InlineData(2, 2, 0x30, CapabilitySupport.Supported)]   // the same ID in table 2 is the pairing list
    [InlineData(2, 1, 0x27, CapabilitySupport.Automatic)]   // keep-alive
    [InlineData(2, 2, 0x63, CapabilitySupport.Automatic)]
    [InlineData(1, 1, 0x23, CapabilitySupport.Automatic)]
    [InlineData(2, 2, 0x72, CapabilitySupport.NotSupported)] // karaoke
    [InlineData(2, 1, 0x00, CapabilitySupport.NotSupported)]
    public void Support_TellsWhyACapabilityHasNoControl(int generation, int table, byte id, CapabilitySupport support) =>
        Assert.Equal(support, FeatureCatalog.Support((ProtocolGeneration)generation, Table(table), id));

    // ------------------------------------------------------------------ battery queries, A1 to A3

    [Theory]
    [InlineData(2, "T1 20", "T1 2200")]
    [InlineData(2, "T1 21 22", "T1 2201, T1 2202")]
    [InlineData(2, "T1 28", "T1 2208")]
    [InlineData(2, "T1 29 2A", "T1 2209, T1 220A")]
    [InlineData(2, "T1 20 21 22 28 29 2A", "T1 2208, T1 2209, T1 220A")] // the variant with a threshold says more
    [InlineData(2, "T1 21 2A", "T1 220A, T1 2201")]
    [InlineData(2, "T2 20", "")] // auto standby
    [InlineData(2, null, "T1 2200, T1 2201, T1 2202")]
    [InlineData(1, "T1 11", "T1 1000")]
    [InlineData(1, "T1 15 18", "T1 1001, T1 1002")]
    [InlineData(1, null, "T1 1000")]
    public void Battery_AsksForTheDeclaredKinds(int generation, string? capabilities, string queries) =>
        Assert.Equal(queries, string.Join(", ", BatteryViewModel.Queries(new CardBench(generation, capabilities).Context)
            .Select(q => new ProtocolMessage(q.Table, q.Payload).ToString())));
}
