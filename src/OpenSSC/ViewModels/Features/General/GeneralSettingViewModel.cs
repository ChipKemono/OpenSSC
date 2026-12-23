using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.General;

/// <summary>
/// A device-defined setting (spec §4.9 "general settings", sub-functions 0xD1 to 0xD4). The device
/// supplies its own title and summary, so these cover features OpenSSC has no name for, such as a
/// touch-panel switch. Generation 2: setting kind at offset 2, value at offset 3 (0x00 = on).
/// Generation 1: setting kind at offset 2 (0x01 on/off, 0x02 list), value at offset 3 (0x01 = on).
/// Some devices send identifiers instead of text; well-known ones get OpenSSC's own name and explanation.
/// </summary>
public sealed partial class GeneralSettingViewModel : FeatureViewModel
{
    private readonly SettingAddress _address;
    private readonly OnOffCoding _coding;
    private ProtocolMessage? _last;

    public GeneralSettingViewModel(FeatureContext context, byte subFunction)
        : base(context, FeatureSection.System, $"Unidentified setting {subFunction - 0xD0}", Glyphs.AdvancedSettings)
    {
        _address = GeneralSettingCodec.Address(subFunction);
        _coding = context.IsGen2 ? OnOffCoding.ZeroIsOn : OnOffCoding.OneIsOn;
        Description = "The device has this setting, but doesn't say what it is for";
    }

    public static IEnumerable<byte> SubFunctionsFor(FeatureContext c) =>
        new byte[] { 0xD1, 0xD2, 0xD3, 0xD4 }.Where(id => c.Capabilities.Has(ControlTable.Table1, id));

    public ObservableCollection<ValueOption> Options { get; } = new();

    [ObservableProperty] private bool _isList;
    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private ValueOption? _selected;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(_address.Table, _address.Build(Operation.CapabilityQuery));
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (_address.IsCapability(message) && GeneralSettingCodec.DecodeCapability(message, generation1: !Context.IsGen2) is { } description)
        {
            var known = description.TitleKey is { } key ? KnownSetting(key) : null;
            if ((known?.Title ?? description.Title) is { } title)
            {
                Title = title;
                OnPropertyChanged(nameof(Title));
            }
            if ((known?.Description ?? description.Summary) is { } summary) Description = summary;
            else if (description.Title is not null) Description = "A setting this device names itself";
            IsList = description.Kind == GeneralSettingKind.List;
            IsExperimental = IsList;
            return;
        }
        if (!_address.IsParameter(message) || !message.HasBytes(4)) return;
        _last = message;
        // The setting kind byte: generation 2 uses 0x01 for a list, generation 1 uses 0x02.
        if (message[2] == (Context.IsGen2 ? (byte)GeneralSettingKind.List : (byte)0x02)) IsList = true;

        if (IsList)
        {
            // List entries are not described by the protocol; show them by position.
            for (int i = Options.Count; i <= Math.Max(message[3], (byte)3); i++) Options.Add(new ValueOption((byte)i, $"Option {i + 1}"));
            Selected = Options.Find(message[3]);
        }
        else if (OnOff.Decode(message[3], _coding) is { } on)
        {
            IsOn = on;
        }
        IsAvailable = true;
    }

    /// <summary>
    /// Names and explanations for settings that devices identify by key instead of text. The keys
    /// are what the devices send; the wording is OpenSSC's own.
    /// </summary>
    private (string Title, string Description)? KnownSetting(string key)
    {
        string normalised = key.EndsWith("_SETTING", StringComparison.Ordinal) ? key[..^"_SETTING".Length] : key;
        return normalised switch
        {
            "TOUCH_PANEL" or "TOUCH_SENSOR" or "TOUCH_SENSOR_CONTROL_PANEL" => ("Touch controls",
                Context.Model?.Category switch
                {
                    DeviceCategory.OverEar =>
                        "Turns the touch panel on the right earcup on or off. Turn it off to stop accidental taps and swipes.",
                    DeviceCategory.Earbuds =>
                        "Turns the touch sensors on the earbuds on or off. Turn them off to stop accidental taps.",
                    _ => "Turns the device's touch controls on or off. Turn them off to stop accidental touches.",
                }),
            "MULTIPOINT" or "MULTI_POINT" or "MULTIPOINT_CONNECTION" => ("Multipoint",
                "Stay connected to two devices at once, such as your phone and this PC. Only one of them can play at a time."),
            _ => null,
        };
    }

    partial void OnIsOnChanged(bool value) => Write(OnOff.Encode(value, _coding));

    partial void OnSelectedChanged(ValueOption? value)
    {
        if (value is not null) Write(value.Code);
    }

    private void Write(byte value)
    {
        if (IsApplyingDeviceState || _last is null) return;
        var payload = _address.ToSet(_last);
        payload[3] = value;
        Send(_address.Table, payload);
    }
}
