using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;

namespace OpenSSC.Core.Tests;

public class CodecTests
{
    private static ProtocolMessage T1(string hex) => new(ControlTable.Table1, Convert.FromHexString(hex));
    private static ProtocolMessage T2(string hex) => new(ControlTable.Table2, Convert.FromHexString(hex));

    [Fact]
    public void Capabilities_Gen2PairsAreDetectedFromLength()
    {
        var caps = CapabilityParser.Parse(T1("070003" + "5400" + "5500" + "8300"), ProtocolGeneration.Gen2);

        Assert.Equal([0x54, 0x55, 0x83], caps.Select(c => c.Id));
        Assert.All(caps, c => Assert.Equal((byte)0x00, c.Detail));
    }

    [Fact]
    public void Capabilities_SingleByteEntriesAreDetectedFromLength()
    {
        var caps = CapabilityParser.Parse(T1("070004" + "11135162"), ProtocolGeneration.Gen1);

        Assert.Equal([0x11, 0x13, 0x51, 0x62], caps.Select(c => c.Id));
        Assert.All(caps, c => Assert.Null(c.Detail));
    }

    [Fact]
    public void ProtocolInfo_EightBytesMeansGeneration2()
    {
        var info = ProtocolInfo.Decode(Convert.FromHexString("0100000000210000"));

        Assert.Equal(ProtocolGeneration.Gen2, info.Generation);
        Assert.Equal(0x21u, info.Revision);
        Assert.True(info.Table2Available);
        Assert.Equal(ProtocolGeneration.Gen1, ProtocolInfo.Decode(Convert.FromHexString("01000200")).Generation);
    }

    [Fact]
    public void Battery_DecodesEarbudsAndCase()
    {
        var lr = BatteryCodec.Decode(T1("230146004101"), ProtocolGeneration.Gen2)!;
        var single = BatteryCodec.Decode(T1("11004601"), ProtocolGeneration.Gen1)!;

        Assert.Equal(BatteryKind.LeftRight, lr.Kind);
        Assert.Equal(70, lr.Primary!.Value.Percent);
        Assert.True(lr.Right!.Value.IsCharging);
        Assert.Equal(BatteryKind.Single, single.Kind);
        Assert.True(single.Primary!.Value.IsCharging);
    }

    [Fact]
    public void NoiseControl_Layout17_DecodesAndSwitchesToAmbient()
    {
        // Observed on a WH-1000XM5: change complete, effect on, noise cancelling, normal ambient, level 20.
        var reply = T1("6717010100" + "0014");
        var state = NoiseControlCodec.Decode(reply, ProtocolGeneration.Gen2)!;

        Assert.Equal(NoiseMode.NoiseCancelling, state.Mode);
        Assert.Equal(20, state.AmbientLevel);

        var set = NoiseControlCodec.Encode(reply, ProtocolGeneration.Gen2, new NoiseControlRequest(NoiseMode.Ambient, VoiceFocus: true, AmbientLevel: 5));
        Assert.Equal("68170101010105", Convert.ToHexString(set));
    }

    [Fact]
    public void NoiseControl_Layout17_OffKeepsModeByte()
    {
        var reply = T1("67170101010010");
        var set = NoiseControlCodec.Encode(reply, ProtocolGeneration.Gen2, new NoiseControlRequest(NoiseMode.Off));

        Assert.Equal("68170100010010", Convert.ToHexString(set));
        Assert.Equal(NoiseMode.Off, NoiseControlCodec.Decode(new ProtocolMessage(ControlTable.Table1, [0x69, .. set.Skip(1)]), ProtocolGeneration.Gen2)!.Mode);
    }

    [Fact]
    public void NoiseControl_Gen1_MatchesPublicTraffic()
    {
        var reply = T1("6702110202010000");
        var state = NoiseControlCodec.Decode(reply, ProtocolGeneration.Gen1)!;
        Assert.Equal(NoiseMode.NoiseCancelling, state.Mode);

        var ambient = NoiseControlCodec.Encode(reply, ProtocolGeneration.Gen1, new NoiseControlRequest(NoiseMode.Ambient, VoiceFocus: false, AmbientLevel: 12));
        Assert.Equal("680211020001000C", Convert.ToHexString(ambient));

        var off = NoiseControlCodec.Encode(reply, ProtocolGeneration.Gen1, new NoiseControlRequest(NoiseMode.Off));
        Assert.Equal(0x00, off[2]);
    }

    [Fact]
    public void Equalizer_DecodesHighPowerBassLayout()
    {
        var state = EqualizerCodec.Decode(T1("5703" + "10" + "02" + "03" + "0A0B0C"), ProtocolGeneration.Gen2)!;

        Assert.Equal(0x10, state.Preset);
        Assert.Equal((byte)0x02, state.BassMode);
        Assert.Equal([10, 11, 12], state.Bands);
        Assert.Equal("5803100200", Convert.ToHexString(EqualizerCodec.SelectPreset(0x03, 0x10, 0x02)));
    }

    [Fact]
    public void Equalizer_CapabilityPresetListOnlyAcceptedWhenExact()
    {
        var withList = EqualizerCodec.DecodeCapability(T1("5100" + "0615" + "02" + "10" + "03414243" + "11" + "00"));
        var garbled = EqualizerCodec.DecodeCapability(T1("5100" + "0615" + "05" + "10"));

        Assert.Equal(6, withList.BandCount);
        Assert.Equal([0x10, 0x11], withList.Presets!.Select(p => p.Code));
        Assert.Equal("ABC", withList.Presets![0].Name);
        Assert.Null(garbled.Presets);
        Assert.Equal(21, garbled.Steps);
    }

    [Fact]
    public void CustomEq_DecodesBandLabels()
    {
        var labels = CustomEqCodec.DecodeBandLabels(T1("5B31" + "03" + "01003F" + "0103E8" + "100001"));

        Assert.Equal(["63", "1k", "Clear Bass"], labels!);
    }

    [Fact]
    public void HostList_DecodesEntriesWithClassAndPlaybackSlot()
    {
        var address = Convert.ToHexString("A4:C3:F0:85:1D:01"u8.ToArray());
        var name = Convert.ToHexString("Pixel"u8.ToArray());
        var list = HostListCodec.DecodeList(T2("3702" + "01" + address + "01" + "5A020C" + "05" + name + "01"))!;

        var host = Assert.Single(list.Hosts);
        Assert.Equal("A4:C3:F0:85:1D:01", host.Address);
        Assert.Equal(1, host.Slot);
        Assert.Equal(0x5A020Cu, host.ClassOfDevice);
        Assert.Equal("Pixel", host.Name);
        Assert.Equal(1, list.PlaybackSlot);
    }

    [Fact]
    public void HostList_DecodesActionResult()
    {
        var address = Convert.ToHexString("A4:C3:F0:85:1D:01"u8.ToArray());
        var result = HostListCodec.DecodeResult(T2("3D02" + "01" + "11" + address))!;

        Assert.Equal(HostAction.Connect, result.Action);
        Assert.False(ConnectionValues.IsSuccess(result.Result));
        Assert.Equal("A4:C3:F0:85:1D:01", result.Address);
    }

    [Fact]
    public void GeneralSetting_ReadsTitleWithOrWithoutFormatByte()
    {
        var withFormat = GeneralSettingCodec.DecodeCapability(T1("D1D1" + "00" + "00" + "05" + Convert.ToHexString("Touch"u8.ToArray())))!;
        var identifier = GeneralSettingCodec.DecodeCapability(T1("D1D1" + "00" + "0B" + Convert.ToHexString("TOUCH_PANEL"u8.ToArray())))!;

        Assert.Equal("Touch", withFormat.Title);
        Assert.Equal("Touch panel", identifier.Title);
    }

    [Fact]
    public void GeneralSetting_Gen1ReadsIdentifiersAndTheKindAfterThem()
    {
        static string Text(string t) => $"{t.Length:X2}" + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(t));
        var onOff = GeneralSettingCodec.DecodeCapability(T1("D1D2" + "02" + Text("MULTIPOINT_SETTING") + Text("MULTIPOINT_SETTING_SUMMARY") + "01"), generation1: true)!;
        var list = GeneralSettingCodec.DecodeCapability(T1("D1D1" + "01" + Text("Sound mode") + Text("Pick one") + "02"), generation1: true)!;

        Assert.Equal("MULTIPOINT_SETTING", onOff.TitleKey);
        Assert.Equal("Multipoint setting", onOff.Title);
        Assert.Null(onOff.Summary);
        Assert.True(onOff.SummaryIsKey);
        Assert.Equal(GeneralSettingKind.OnOff, onOff.Kind);
        Assert.Equal("Sound mode", list.Title);
        Assert.Equal("Pick one", list.Summary);
        Assert.Equal(GeneralSettingKind.List, list.Kind);
    }

    [Fact]
    public void SettingAddress_ToSetKeepsUnknownFields()
    {
        var address = new SettingAddress(ControlTable.Table1, 0xF0, 0x02);

        Assert.Equal("F80201AABB", Convert.ToHexString(address.ToSet(T1("F90201AABB"))));
        Assert.Equal("FC0201", Convert.ToHexString(address.ToSet(T1("FB0201"))));
        Assert.Equal("F40201", Convert.ToHexString(address.ToSet(T1("F30201"))));
    }

    [Theory]
    [InlineData("WH-1000XM5", "WH-1000XM5")]
    [InlineData("LE_WH-1000XM5", "WH-1000XM5")]
    [InlineData("WH-1000XM4C", "WH-1000XM4C")]
    [InlineData("ULT FIELD 7", "SRS-ULT70")]
    [InlineData("LinkBuds S", "WF-LS900N")]
    [InlineData("SRS-ULT900AC", "SRS-ULT900AC")]
    [InlineData("WH-CH520 (2)", "WH-CH520")]
    [InlineData("Ann's WH-1000XM5", "WH-1000XM5")]
    [InlineData("WH1000XM5", "WH-1000XM5")]
    [InlineData("SRS-XB43B", "SRS-XB43")]    // a colour
    [InlineData("SRS-XB402G", "SRS-XB402")]  // a region
    public void ModelCatalog_MatchesNamesAndAliases(string name, string model) =>
        Assert.Equal(model, ModelCatalog.Match(name)!.Model);

    [Theory]
    [InlineData("WF-1000XM7")]  // not a WF-1000X
    [InlineData("LinkBudsPro")]
    [InlineData("HT-ST500")]    // not an HT-ST5
    [InlineData("SRS-XB100")]
    public void ModelCatalog_DoesNotTakeALongerNameForAKnownModel(string name)
    {
        Assert.Null(ModelCatalog.Match(name));
        Assert.NotNull(ModelCatalog.GuessFamily(name)); // the icon is still right
    }

    /// <summary>The catalogue can't tell a renamed pair ("LinkBuds of Ann") from a later model, but it isn't a LinkBuds S.</summary>
    [Fact]
    public void ModelCatalog_LaterLinkBudsAreNotTheLinkBudsS() => Assert.Equal("WF-L900", ModelCatalog.Match("LinkBuds S2")!.Model);

    [Fact]
    public void ModelCatalog_MatchesItsOwnNames() => Assert.All(ModelCatalog.All, model =>
    {
        Assert.Equal(model, ModelCatalog.Match(model.Model));
        Assert.All(model.Aliases, alias => Assert.Equal(model, ModelCatalog.Match(alias)));
    });

    [Fact]
    public void ModelCatalog_IgnoresOtherDevices()
    {
        Assert.Null(ModelCatalog.Match("Surface Keyboard"));
        Assert.Equal(DeviceCategory.Earbuds, ModelCatalog.GuessFamily("WF-9000XM9"));
    }
}
