using OpenSSC.Core.Messages;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.Generic;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>
/// Every simple setting: the capability that brings it up, what it asks, what it shows, and the one
/// byte it changes. The IDs are those of docs/audit/PROTOCOLS.md: D, generation, query.
/// </summary>
public class SettingDefinitionTests
{
    /// <param name="Reply">A parameter reply. 5A stands for a byte nobody knows: a set must send it back unchanged.</param>
    /// <param name="Shows">"on", "off" or the choice the reply stands for.</param>
    /// <param name="Change">What the user picks instead, and <paramref name="Set"/> the bytes that must follow.</param>
    private sealed record Row(string Id, string Title, string Capability, string Queries, string Reply, string Shows, string Change, string Set)
    {
        public int Generation => Id[2] - '0';
        public string Key => $"{Id} {Title}";
        public bool Experimental { get; init; }
    }

    /// <summary>Layouts from the spec (§4.9, §5.1, §5.2) or confirmed on hardware: "Inferred: no" in PROTOCOLS.md.</summary>
    private static readonly Row[] Confirmed =
    [
        // Generation 2. A status query comes first, except where the device has none.
        new("D-2-E601", "DSEE upscaling", "T1 E2", "T1 E201, T1 E601", "T1 E701005A", "off", "on", "T1 E801015A"),
        new("D-2-8630", "Sound field optimisation", "T1 83", "T1 8230, T1 8630", "T1 8730005A", "on", "off", "T1 8830015A"),
        new("D-2-3601", "Keep sound on the playing device", "T2 31", "T2 3601", "T2 3701005A", "on", "off", "T2 3801015A"),
        new("D-2-E600", "Bluetooth connection quality", "T1 E1", "T1 E200, T1 E600", "T1 E700005A", "Prefer sound quality", "Prefer stable connection", "T1 E800015A"),
        new("D-2-260C", "Battery care", "T1 2C", "T1 220C, T1 260C", "T1 270C005A", "on", "off", "T1 280C015A"),
        new("D-2-2601", "Battery care", "T2 22", "T2 2201, T2 2601", "T2 2701015A", "off", "on", "T2 2801005A"),
        // Generation 1: 01 = on, after a byte that stays as it was.
        new("D-1-E602", "DSEE upscaling", "T1 E2", "T1 E602", "T1 E70200015A", "on", "off", "T1 E80200005A"),
        new("D-1-F603", "Pause when taken off", "T1 F3", "T1 F603", "T1 F70300015A", "on", "off", "T1 F80300005A"),
        new("D-1-460101", "Voice prompts", "T1 39", "T2 460101", "T2 470101015A", "on", "off", "T2 480101005A"),
    ];

    /// <summary>
    /// Characterisation: records what the code sends today, not confirmed by a source. The
    /// capabilities and most sub-functions are in the spec (§5.1); where the value sits, and the
    /// sub-functions it doesn't give, are inferred from the shared pattern.
    /// </summary>
    private static readonly Row[] Characterisation =
    [
        // Sound
        new("D-2-E60B", "DSEE upscaling", "T1 ED", "T1 E20B, T1 E60B", "T1 E70B015A", "on", "off", "T1 E80B005A"),
        new("D-2-B600", "Spatial sound", "T1 B0", "T1 B200, T1 B600", "T1 B700015A", "off", "on", "T1 B800005A"),
        new("D-2-E607", "Sound leakage reduction", "T1 E9", "T1 E207, T1 E607", "T1 E707005A", "on", "off", "T1 E807015A"),
        new("D-2-8631", "TV audio clarity", "T1 84", "T1 8231, T1 8631", "T1 873100025A", "on", "off", "T1 883101025A"),
        new("D-2-8631", "TV audio sync", "T1 84", "T1 8631", "T1 873100025A", "20 ms", "50 ms", "T1 883100055A"),
        new("D-2-5640", "Button sound effect", "T1 58", "T1 5240, T1 5640", "T1 5740025A", "Bass mode 1", "Venue", "T1 5840065A"),
        new("D-1-4601", "Virtual venue", "T1 41", "T1 4601", "T1 47015A00", "Off", "Club", "T1 48015A02"),
        new("D-1-4602", "Sound position", "T1 42", "T1 4602", "T1 47025A03", "Front", "Rear left", "T1 48025A11"),
        // Noise control
        new("D-2-7600", "Adjust noise control by activity", "T1 70", "T1 7200, T1 7600", "T1 7700005A", "on", "off", "T1 7800015A"),
        new("D-2-7601", "Adaptive control", "T1 71", "T1 7201, T1 7601", "T1 7701015A", "off", "on", "T1 7801005A"),
        // Controls
        new("D-2-F601", "Pause when taken off", "T1 F1", "T1 F201, T1 F601", "T1 F701005A", "on", "off", "T1 F801015A"),
        new("D-2-B601", "Start playback automatically", "T1 B1", "T1 B201, T1 B601", "T1 B701015A", "off", "on", "T1 B801005A"),
        new("D-2-B602", "Start playback automatically", "T1 B8", "T1 B202, T1 B602", "T1 B702005A", "on", "off", "T1 B802015A"),
        new("D-2-F604", "Voice assistant", "T1 F4", "T1 F204, T1 F604", "T1 F704305A", "Phone's voice assistant", "Amazon Alexa", "T1 F804325A"),
        new("D-2-F605", "Wake word", "T1 F5", "T1 F205, T1 F605", "T1 F705015A", "off", "on", "T1 F805005A"),
        new("D-2-F60F", "Head gestures", "T1 FF", "T1 F20F, T1 F60F", "T1 F70F005A", "on", "off", "T1 F80F015A"),
        new("D-2-F60A", "Automatic volume", "T1 FA", "T1 F20A, T1 F60A", "T1 F70A005A", "on", "off", "T1 F80A015A"),
        new("D-2-F600", "Vibration", "T1 F0", "T1 F200, T1 F600", "T1 F700015A", "off", "on", "T1 F800005A"),
        new("D-2-F60B", "Microphone control", "T2 F9", "T2 F20B, T2 F60B", "T2 F70B005A", "on", "off", "T2 F80B015A"),
        new("D-2-F607", "Ear tip material", "T1 F7", "T1 F607", "T1 F70702025A", "Hybrid silicone", "Polyurethane foam", "T1 F80701025A"),
        new("D-2-F607", "Ear tip size", "T1 F7", "T1 F607", "T1 F70702025A", "Medium", "Large", "T1 F80702035A"),
        new("D-1-F601", "Vibration", "T1 F1", "T1 F601", "T1 F7015A01", "on", "off", "T1 F8015A00"),
        // Lights
        new("D-2-F610", "Default light colour", "T2 FE", "T2 F210, T2 F610", "T2 F710005A", "Multicolour", "Custom colour", "T2 F810025A"),
        // Connections
        new("D-2-3603", "Music hand-over", "T2 34", "T2 3203, T2 3603", "T2 3703015A", "off", "on", "T2 3803005A"),
        new("D-2-F609", "Switch to the playing device", "T2 F7", "T2 F209, T2 F609", "T2 F709005A", "on", "off", "T2 F809015A"),
        new("D-2-F60A", "Switch to the playing device", "T2 F8", "T2 F20A, T2 F60A", "T2 F70A015A", "off", "on", "T2 F80A005A"),
        new("D-2-F60C", "Input", "T2 FA", "T2 F00C, T2 F20C, T2 F60C", "T2 F70C025A", "Bluetooth", "USB-C", "T2 F80C065A"),
        new("D-2-E602", "Bluetooth connection quality", "T1 E3", "T1 E202, T1 E602", "T1 E702015A", "Prefer stable connection", "Prefer sound quality", "T1 E802005A"),
        new("D-2-E605", "Audio connection", "T1 E7", "T1 E205, T1 E605", "T1 E705005A", "Classic Bluetooth audio", "LE Audio", "T1 E805015A"),
        new("D-2-6602", "LE Audio mode", "T2 62", "T2 6202, T2 6602", "T2 6702005A", "High reliability", "Low latency", "T2 6802015A"),
        new("D-2-B610", "Bluetooth LE connection", "T1 B2", "T1 B210, T1 B610", "T1 B710005A", "on", "off", "T1 B810015A"),
        new("D-1-E601", "Bluetooth connection quality", "T1 E1", "T1 E601", "T1 E7015A00", "Prefer sound quality", "Prefer stable connection", "T1 E8015A01"),
        // Battery and power
        new("D-2-2606", "Power saving", "T1 26", "T1 2206, T1 2606", "T1 2706015A", "off", "on", "T1 2806005A"),
        new("D-2-260E", "Extended battery life", "T1 2E", "T1 220E, T1 260E", "T1 270E015A", "off", "on", "T1 280E005A"),
        new("D-2-2600", "Auto standby", "T2 20", "T2 2200, T2 2600", "T2 2700005A", "on", "off", "T2 2800015A"),
        new("D-2-260D", "Connect from standby", "T1 2D", "T1 220D, T1 260D", "T1 270D005A", "on", "off", "T1 280D015A"),
        new("D-2-260F", "Touch panel light", "T1 2F", "T1 220F, T1 260F", "T1 270F015A", "off", "on", "T1 280F005A"),
        new("D-1-F602", "Power saving", "T1 F2", "T1 F602", "T1 F7025A00", "off", "on", "T1 F8025A01"),
        // System
        new("D-2-4601", "Voice prompts", "T2 41", "T2 4201, T2 4601", "T2 470100015A", "on", "off", "T2 480101015A"),
        new("D-2-4602", "Voice prompts", "T2 42", "T2 4202, T2 4602", "T2 470201015A", "off", "on", "T2 480200015A"),
        new("D-2-4620", "Voice prompts", "T2 44", "T2 4220, T2 4620", "T2 472000015A", "on", "off", "T2 482001015A"),
        new("D-2-4600", "Voice prompts", "T2 40", "T2 4200, T2 4600", "T2 4700005A", "on", "off", "T2 4800015A"),
        new("D-2-4601", "Voice prompt language", "T2 41", "T2 4601", "T2 470100015A", "English", "German", "T2 480100035A"),
        new("D-2-4602", "Voice prompt language", "T2 42", "T2 4602", "T2 470200F05A", "Chinese", "Portuguese (Brazil)", "T2 4802000D5A"),
        new("D-2-4620", "Voice prompt language", "T2 44", "T2 4620", "T2 4720000F5A", "Korean", "Turkish", "T2 482000105A"),
        new("D-2-4630", "Spoken battery level", "T2 46", "T2 4230, T2 4630", "T2 4730015A", "off", "on", "T2 4830005A"),
        new("D-2-4631", "Power on and off sound", "T2 47", "T2 4231, T2 4631", "T2 4731005A", "on", "off", "T2 4831015A"),
        new("D-2-4632", "Effect beeps", "T2 48", "T2 4232, T2 4632", "T2 4732005A", "on", "off", "T2 4832015A"),
    ];

    private static readonly Row[] Rows = [.. Confirmed, .. Characterisation.Select(r => r with { Experimental = true })];

    public static TheoryData<string> Keys => new(Rows.Select(r => r.Key));
    public static TheoryData<string> KeysWithStatus => new(Rows.Where(r => StatusQuery(r) is not null).Select(r => r.Key));

    /// <summary>The operation is the second digit of the ID: 2 asks for the status, 3 answers and 5 notifies.</summary>
    private static string? StatusQuery(Row row) => row.Queries.Split(", ").SingleOrDefault(q => q[4] == '2');

    private static (CardBench Bench, GenericSettingViewModel Card, Row Row) Open(string key)
    {
        var row = Rows.Single(r => r.Key == key);
        var bench = new CardBench(row.Generation, row.Capability);
        return (bench, bench.Cards.OfType<GenericSettingViewModel>().Single(c => c.Title == row.Title), row);
    }

    private static string Shown(GenericSettingViewModel card) => card switch
    {
        ToggleSettingViewModel toggle => toggle.IsOn ? "on" : "off",
        ChoiceSettingViewModel choice => choice.Selected?.Label ?? "nothing",
        _ => throw new NotSupportedException(),
    };

    private static void Choose(GenericSettingViewModel card, string value)
    {
        if (card is ToggleSettingViewModel toggle) toggle.IsOn = value == "on";
        else ((ChoiceSettingViewModel)card).Selected = ((ChoiceSettingViewModel)card).Options.Single(o => o.Label == value);
    }

    /// <summary>The message with its operation moved by one: what a device sends after a query or a set.</summary>
    private static string Next(string message) => $"{message[..3]}{Convert.FromHexString(message[3..5])[0] + 1:X2}{message[5..]}";

    [Fact]
    public void EveryDefinitionHasARow()
    {
        static string Describe(int generation, string title, string capabilities) => $"generation {generation}, {capabilities}: {title}";
        var defined = SettingDefinitions.All.Select(d => Describe((int)d.Generation, d.Title,
            // Generation 1 lists everything in its table-1 list, whatever table the setting uses.
            $"{(d.Address.Table == ControlTable.Table2 && (int)d.Generation == 2 ? "T2" : "T1")} {Convert.ToHexString(d.Capabilities)}"));

        Assert.Equal(defined.Order(), Rows.Select(r => Describe(r.Generation, r.Title, r.Capability)).Order());
    }

    [Theory, MemberData(nameof(Keys))]
    public void AsksThenShowsTheReply(string key)
    {
        var (bench, card, row) = Open(key);
        Assert.Equal(row.Queries.Split(", "), CardBench.Queries(card));
        Assert.Equal(row.Experimental, card.IsExperimental);

        // The other table, or a message without a value, says nothing about this setting.
        bench.Receive((row.Reply[1] == '1' ? "T2" : "T1") + row.Reply[2..], row.Reply[..7]);
        Assert.False(card.IsAvailable);

        bench.Receive(row.Reply);
        Assert.True(card.IsAvailable);
        Assert.Equal(row.Shows, Shown(card));
    }

    [Theory, MemberData(nameof(Keys))]
    public void AChangeSendsTheLastReportWithOneByteEdited(string key)
    {
        var (bench, card, row) = Open(key);
        Choose(card, row.Change); // before the device has reported anything there is nothing to edit
        bench.AssertSent();
        bench.Receive(row.Reply);

        Choose(card, row.Change);
        bench.AssertSent(row.Set);
        Choose(card, row.Change); // no change, no message
        bench.AssertSent();
    }

    [Theory, MemberData(nameof(Keys))]
    public void ANotificationUpdatesTheCard(string key)
    {
        var (bench, card, row) = Open(key);
        bench.Receive(row.Reply, Next(row.Set));
        Assert.Equal(row.Change, Shown(card));

        // The next change starts from the notification, so it leads back to the first report.
        Choose(card, row.Shows);
        bench.AssertSent(Next(row.Reply));
    }

    [Theory, MemberData(nameof(KeysWithStatus))]
    public void AnUnavailableStatusTurnsTheCardOff(string key)
    {
        var (bench, card, row) = Open(key);
        string query = StatusQuery(row)!;
        bench.Receive(row.Reply, Next(query) + "01");
        Assert.False(card.IsEnabled);
        Assert.Equal("Not available right now", card.DisplayDescription);

        bench.Receive($"{query[..4]}5{query[5..]}00");
        Assert.True(card.IsEnabled);
    }

    // ------------------------------------------------------------------ choosing between definitions

    /// <summary>Several definitions of one setting: the first the device declares is used (PROTOCOLS.md, "Simple settings").</summary>
    [Theory]
    [InlineData("T1 E2 ED", "DSEE upscaling", "T1 E601")]
    [InlineData("T1 B1 B8", "Start playback automatically", "T1 B601")]
    [InlineData("T2 F7 F8", "Switch to the playing device", "T2 F609")]
    [InlineData("T1 E1 E3", "Bluetooth connection quality", "T1 E600")]
    [InlineData("T1 2C, T2 22", "Battery care", "T1 260C")]
    [InlineData("T2 40 41 42 44", "Voice prompts", "T2 4601")]
    [InlineData("T2 40 42 44", "Voice prompts", "T2 4602")]
    [InlineData("T2 40 44", "Voice prompts", "T2 4620")]
    [InlineData("T2 41 42 44", "Voice prompt language", "T2 4601")]
    [InlineData("T2 42 44", "Voice prompt language", "T2 4602")]
    [InlineData(null, "Voice prompts", "T2 4601")]
    [InlineData(null, "DSEE upscaling", "T1 E601")]
    public void OnlyTheFirstDeclaredVariantIsUsed(string? capabilities, string title, string query) =>
        Assert.Equal(query, CardBench.Queries(new CardBench(2, capabilities).Cards.Single(c => c.Title == title))[^1]);

    // ------------------------------------------------------------------ details

    [Theory] // the engine's name: the catalogue's first, then what the upscaling indicator says (spec §4.9, §5.2)
    [InlineData(2, "WH-1000XM5", "DSEE Extreme", "T1 13030001", "DSEE HX")]
    [InlineData(2, "Test device", "DSEE upscaling", "T1 15030301", "DSEE Ultimate")]
    [InlineData(2, "Test device", "DSEE upscaling", "T1 15030901", "DSEE upscaling")] // an engine nobody knows
    [InlineData(2, "Test device", "DSEE upscaling", "T1 15020201", "DSEE upscaling")] // the codec, not the indicator
    [InlineData(1, "WH-1000XM3", "DSEE HX", "T1 15000201", "DSEE Extreme")]
    [InlineData(1, "Test device", "DSEE upscaling", "T1 17000100", "DSEE")]
    public void Upscaling_IsNamedAfterItsEngine(int generation, string model, string before, string indicator, string after)
    {
        var bench = new CardBench(generation, "T1 E2", model);
        var card = bench.Card<ToggleSettingViewModel>();
        Assert.Equal(before, card.Title);
        bench.Receive(indicator);
        Assert.Equal(after, card.Title);
        Assert.False(card.IsAvailable); // a name is not the setting
    }

    [Theory]
    [InlineData("ULT FIELD 7", "STAMINA mode")]
    [InlineData("WH-1000XM5", "Extended battery life")]
    public void Stamina_HasItsOwnNameOnSpeakers(string model, string title) =>
        Assert.Equal(title, new CardBench(2, "T1 2E", model).Card<ToggleSettingViewModel>().Title);

    [Theory] // the byte after the availability says what is in the way (seen on a ULT FIELD 7)
    [InlineData("T1 83300103", "Unavailable while STAMINA mode is on")]
    [InlineData("T1 85300105", "Unavailable while TV sound booster is on")]
    [InlineData("T1 833001EE", "Not available right now")]
    public void SoundField_SaysWhatBlocksIt(string status, string text)
    {
        var bench = new CardBench(2, "T1 83");
        bench.Receive(status);
        Assert.Equal(text, bench.Card<ToggleSettingViewModel>().DisplayDescription);
    }

    #region Characterisation: records what the code sends today, not confirmed by a source

    /// <summary>A list of three inputs was seen on a ULT FIELD 7; the rest is how the code treats other lists.</summary>
    [Theory]
    [InlineData("Test device", "T2 F10C03020001", "Bluetooth, Analogue input, USB")]
    [InlineData("Test device", "T2 F10C020206", "Bluetooth, USB-C")]
    [InlineData("Test device", "T2 F10C020209", "Bluetooth, Option 0x09")]   // a new code is still offered
    [InlineData("Test device", "T2 F10C02E0E1", "Bluetooth, Analogue input, USB, USB-C, Optical, RCA, XLR")] // no known code: not a list
    [InlineData("Test device", "T2 F10C050200", "Bluetooth, Analogue input, USB, USB-C, Optical, RCA, XLR")] // cut short
    [InlineData("ULT FIELD 7", "T2 F10C00", "Bluetooth, Analogue input, USB")] // the catalogue's list for this model
    [InlineData("ULT FIELD 7", "T2 F10C020206", "Bluetooth")]
    public void Input_OffersWhatTheDeviceLists(string model, string capability, string options)
    {
        var bench = new CardBench(2, "T2 FA", model);
        var input = bench.Card<ChoiceSettingViewModel>();
        bench.Receive(capability);
        Assert.Equal(options, string.Join(", ", input.Options.Select(o => o.Label)));
    }

    [Fact]
    public void Input_KeepsTheCurrentChoiceWhenTheListArrivesLater()
    {
        var bench = new CardBench(2, "T2 FA");
        var input = bench.Card<ChoiceSettingViewModel>();
        bench.Receive("T2 F70C06", "T2 F10C020200");
        Assert.Equal("USB-C", input.Selected?.Label);
        Assert.Equal(["Bluetooth", "Analogue input", "USB-C"], input.Options.Select(o => o.Label));
    }

    #endregion

    [Fact]
    public void AnUnknownChoiceIsShownAsItsCode()
    {
        var bench = new CardBench(2, "T1 F4");
        var assistant = bench.Card<ChoiceSettingViewModel>();
        bench.Receive("T1 F70477");
        Assert.Equal("Option 0x77", assistant.Selected?.Label);
        Assert.Contains(assistant.Selected!, assistant.Options);
    }

    [Fact] // spec §4.9: detail 02 of the same sub-function is the language, not the switch
    public void Gen1VoicePrompts_IgnoreTheOtherDetails()
    {
        var bench = new CardBench(1, "T1 39");
        var prompts = bench.Card<ToggleSettingViewModel>();
        bench.Receive("T2 47010201");
        Assert.False(prompts.IsAvailable);
        bench.Receive("T2 47010101", "T2 49010200");
        Assert.True(prompts.IsAvailable && prompts.IsOn);
    }
}
