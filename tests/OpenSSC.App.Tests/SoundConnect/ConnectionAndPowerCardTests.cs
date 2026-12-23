using OpenSSC.Core.Values;
using OpenSSC.ViewModels.Features.Connections;
using OpenSSC.ViewModels.Features.General;
using OpenSSC.ViewModels.Features.Power;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>Paired hosts, power, resets and device-described settings, A23 to A29 (spec §4.9, §5.6 to §5.8).</summary>
public class ConnectionAndPowerCardTests
{
    private const string Phone = CardBench.AddressHex;                          // A4:C3:F0:85:1D:01
    private const string ThisPc = "33433A32323A46423A37453A34323A3130";         // 3C:22:FB:7E:42:10
    private const string List = "T2 370202" + Phone + "015A020C05506978656C" + ThisPc + "027A010C0450432031" + "02";

    // ------------------------------------------------------------------ A23, A24 paired hosts

    [Theory]
    [InlineData(2, "T2 30", "T2 3000, T2 3600", true)]
    [InlineData(2, "T2 32", "T2 3002, T2 3602", false)]
    [InlineData(2, "T2 33", "T2 3002, T2 3602", false)]
    [InlineData(1, "T1 38", "T2 3000, T2 3600", true)]
    public void Hosts_Ask(int generation, string capabilities, string queries, bool experimental)
    {
        var card = new CardBench(generation, capabilities).Card<PairedHostsViewModel>();
        Assert.Equal((queries, experimental), (string.Join(", ", CardBench.Queries(card)), card.IsExperimental));
    }

    [Fact]
    public void Hosts_ShowTheDevicesOwnList()
    {
        var bench = new CardBench(2, "T2 31 32");
        var card = bench.Card<PairedHostsViewModel>();
        bench.Receive("T2 3102080200", List);

        Assert.Equal("2 of 2 connected · 2 paired", card.Description);
        Assert.Equal(["Pixel: Connected", "PC 1: Connected · Playing · This PC"], card.Hosts.Select(h => $"{h.DisplayName}: {h.StatusText}"));
        Assert.Equal([true, false], card.Hosts.Select(h => h.CanPlayHere));

        bench.Receive("T2 390201" + Phone + "005A020C05506978656C" + "00");
        Assert.Equal("Pixel: Paired", Assert.Single(card.Hosts.Select(h => $"{h.DisplayName}: {h.StatusText}")));
        Assert.Equal("0 of 2 connected · 1 paired", card.Description);
    }

    [Theory] // action 00 disconnect, 01 connect, 02 unpair; result: action in the high nibble, outcome in the low
    [InlineData(HostAction.Disconnect, "T2 3C0200", "T2 3D020002", "T2 3D020000", null)]
    [InlineData(HostAction.Connect, "T2 3C0201", "T2 3D020112", "T2 3D020110", null)]
    [InlineData(HostAction.Connect, "T2 3C0201", "T2 3D020112", "T2 3D020111", "Pixel: Couldn't connect. Make sure the device is on and in range")]
    [InlineData(HostAction.Unpair, "T2 3C0202", "T2 3D020222", "T2 3D020223", "Pixel: The device is busy. Try again in a moment")]
    public async Task Hosts_ActAndWaitForTheResult(HostAction action, string set, string inProgress, string result, string? message)
    {
        var bench = new CardBench(2, "T2 32");
        var card = bench.Card<PairedHostsViewModel>();
        bench.Receive(List);
        var phone = card.Hosts[0];
        var command = action switch { HostAction.Connect => phone.ConnectCommand, HostAction.Disconnect => phone.DisconnectCommand, _ => phone.UnpairCommand };

        var acting = command.ExecuteAsync(null);
        bench.AssertSent(set + Phone);
        bench.Receive(inProgress + Phone, result + ThisPc); // still busy, and an answer about another host
        Assert.True(phone.IsBusy);
        bench.Channel.Deliver(CardBench.Message(result + Phone));
        await acting;

        bench.AssertSent("T2 3602"); // the list is read again
        Assert.Equal((false, message), (phone.IsBusy, card.Message));
        Assert.Equal(action == HostAction.Unpair ? 1 : 0, bench.Dialogs.Asked.Count);
    }

    [Fact]
    public async Task Hosts_UnpairOnlyAfterAYes()
    {
        var bench = new CardBench(2, "T2 32", confirm: false);
        bench.Receive(List);
        await bench.Card<PairedHostsViewModel>().Hosts[0].UnpairCommand.ExecuteAsync(null);
        Assert.Equal("Unpair Pixel?", Assert.Single(bench.Dialogs.Asked));
        bench.AssertSent();
    }

    [Theory] // spec §5.8, source-switch result
    [InlineData("T2 3D0100", null)]
    [InlineData("T2 3D0102", "Can't switch playback during a call")]
    [InlineData("T2 3D0103", "That device isn't streaming audio")]
    public async Task Hosts_PlayHere(string result, string? message)
    {
        var bench = new CardBench(2, "T2 31 32");
        var card = bench.Card<PairedHostsViewModel>();
        bench.Receive(List);
        var playing = card.Hosts[0].PlayHereCommand.ExecuteAsync(null);
        bench.AssertSent("T2 3C01" + Phone);
        bench.Channel.Deliver(CardBench.Message(result + Phone));
        await playing;
        bench.AssertSent("T2 3602");
        Assert.Equal(message, card.Message);
    }

    [Fact]
    public async Task Hosts_SayWhenTheDeviceDoesNotAnswer()
    {
        var bench = new CardBench(1, "T1 38");
        var card = bench.Card<PairedHostsViewModel>();
        bench.Receive("T2 370001" + Phone + "0105506978656C01");
        Assert.False(card.Hosts[0].CanPlayHere);
        var acting = card.Hosts[0].DisconnectCommand.ExecuteAsync(null);
        bench.AssertSent("T2 3C0000" + Phone);
        bench.Clock.Advance(TimeSpan.FromSeconds(15));
        await acting;
        bench.AssertSent("T2 3600");
        Assert.Equal("Pixel: no answer from Test device", card.Message);
    }

    // ------------------------------------------------------------------ A25 automatic power off

    [Theory] // codes: spec §5.6; generation 2 keeps the last timer at offset 3
    [InlineData(2, "T1 24", "T1 2604", "T1 27040101", "After 30 minutes", 0x02, "T1 28040202", "T1 29041102", "Don't turn off")]
    [InlineData(2, "T1 24", "T1 2604", "T1 27040101", "After 30 minutes", 0x11, "T1 28041101", "T1 29040303", "After 3 hours")]
    [InlineData(2, "T1 25", "T1 2605", "T1 27051003", "When taken off", 0x00, "T1 28050000", "T1 29051000", "When taken off")]
    [InlineData(2, "T1 24 25", "T1 2605", "T1 27051103", "Don't turn off", 0x10, "T1 28051003", "T1 29050403", "After 15 minutes")]
    [InlineData(1, "T1 F4", "T1 F604", "T1 F704011100", "Don't turn off", 0x03, "T1 F804010300", "T1 F904010100", "After 30 minutes")]
    public void AutomaticPowerOff(int generation, string capabilities, string query, string reply, string shows, byte change, string set, string notification, string then)
    {
        var bench = new CardBench(generation, capabilities);
        var card = bench.Card<AutoPowerOffViewModel>();
        Assert.Equal([query], CardBench.Queries(card));
        bench.Receive(reply);
        Assert.Equal((true, shows), (card.IsAvailable, card.Selected!.Label));
        card.Selected = card.Options.Find(change);
        bench.AssertSent(set);
        bench.Receive(notification);
        Assert.Equal(then, card.Selected!.Label);
    }

    [Fact]
    public void AutomaticPowerOff_ShowsAnUnknownCode()
    {
        var bench = new CardBench(2, "T1 24");
        bench.Receive("T1 27040700");
        Assert.Equal("Option 0x07", bench.Card<AutoPowerOffViewModel>().Selected!.Label);
    }

    // ------------------------------------------------------------------ A26, A27 turn off and reset

    /// <summary>Power off is in the spec (§4.9). The resets are a characterisation: codes from §5.7, but the message is inferred.</summary>
    [Theory]
    [InlineData(2, "T1 23", "off", "T1 240301")]
    [InlineData(1, "T1 21", "off", "T1 220001")]
    [InlineData(2, "T1 F9", "reset", "T1 F40900")]
    [InlineData(2, "T1 F9", "factory", "T1 F40901")]
    public async Task PowerActions_AskFirst(int generation, string capabilities, string action, string set)
    {
        foreach (bool confirm in new[] { false, true })
        {
            var bench = new CardBench(generation, capabilities, confirm: confirm);
            var card = bench.Card<PowerActionsViewModel>();
            Assert.Empty(CardBench.Queries(card));
            Assert.Equal((action == "off", action != "off"), (card.CanPowerOff, card.CanReset));

            await (action switch { "off" => card.PowerOffCommand, "reset" => card.ResetSettingsCommand, _ => card.FactoryResetCommand }).ExecuteAsync(null);
            Assert.Single(bench.Dialogs.Asked);
            bench.AssertSent(confirm ? [set] : []);
        }
    }

    // ------------------------------------------------------------------ A28 USB port

    #region Characterisation: records what the code sends today, not confirmed by a source

    [Fact] // the states are in the spec (§5.6), the message is inferred
    public void UsbPort()
    {
        var bench = new CardBench(2, "T2 23");
        var card = bench.Card<UsbPortViewModel>();
        Assert.Equal(["T2 2202"], CardBench.Queries(card));
        bench.Receive("T2 230201");
        Assert.Equal((true, false), (card.IsAvailable, card.MoistureDetected));
        bench.Receive("T2 250200");
        Assert.True(card.MoistureDetected);
    }

    #endregion

    // ------------------------------------------------------------------ A29 settings the device describes

    [Theory] // on/off: 00 = on in generation 2, 01 = on in generation 1
    [InlineData(2, "D1", "T1 D7D1000055", "T1 D8D1000155", "T1 D9D1000155")]
    [InlineData(2, "D4", "T1 D7D4000055", "T1 D8D4000155", "T1 D9D4000155")]
    [InlineData(1, "D1", "T1 D7D1010155", "T1 D8D1010055", "T1 D9D1010055")]
    [InlineData(1, "D3", "T1 D7D3010155", "T1 D8D3010055", "T1 D9D3010055")]
    public void DescribedSwitch(int generation, string sub, string on, string setOff, string off)
    {
        var bench = new CardBench(generation, "T1 " + sub);
        var card = bench.Card<GeneralSettingViewModel>();
        Assert.Equal([$"T1 D0{sub}", $"T1 D6{sub}"], CardBench.Queries(card));
        bench.Receive(on);
        Assert.True(card.IsAvailable && card.IsOn && !card.IsList && !card.IsExperimental);
        card.IsOn = false;
        bench.AssertSent(setOff);
        bench.Receive(on, off);
        Assert.False(card.IsOn);
    }

    #region Characterisation: records what the code sends today, not confirmed by a source

    /// <summary>The spec says only that the capability reply carries the device's own text.</summary>
    [Theory]
    [InlineData(2, "T1 D1D1010005546F756368065461702069 74", "T1 D7D10102", "T1 D8D10100")]
    [InlineData(1, "T1 D1D10105546F75636806546170206974 02", "T1 D7D10202", "T1 D8D10200")]
    public void DescribedList(int generation, string capability, string reply, string set)
    {
        var bench = new CardBench(generation, "T1 D1");
        var card = bench.Card<GeneralSettingViewModel>();
        bench.Receive(capability, reply);
        Assert.Equal(("Touch", "Tap it", true, true), (card.Title, card.Description, card.IsList, card.IsExperimental));
        Assert.Equal("Option 3", card.Selected!.Label);
        card.Selected = card.Options[0];
        bench.AssertSent(set);
    }

    /// <summary>Without a name from the device, the card doesn't pretend to know what it is about.</summary>
    [Theory]
    [InlineData("T1 D1D200", "Unidentified setting 2", "The device has this setting, but doesn't say what it is for")]
    [InlineData("T1 D1D2000005546F75636800", "Touch", "A setting this device names itself")]
    public void DescribedSwitch_SaysWhatIsKnownAboutIt(string capability, string title, string description)
    {
        var bench = new CardBench(2, "T1 D2");
        bench.Receive(capability);
        var card = bench.Card<GeneralSettingViewModel>();
        Assert.Equal((title, description), (card.Title, card.Description));
    }

    [Theory]
    [InlineData("0B544F5543485F50414E454C", "Touch controls")]     // TOUCH_PANEL
    [InlineData("0A4D554C5449504F494E54", "Multipoint")]           // MULTIPOINT
    [InlineData("054D595F4944", "My id")]                          // MY_ID
    public void DescribedByAKey_GetsReadableWords(string key, string title)
    {
        var bench = new CardBench(1, "T1 D1");
        bench.Receive($"T1 D1D102{key}0001");
        Assert.Equal(title, bench.Card<GeneralSettingViewModel>().Title);
    }

    #endregion
}
