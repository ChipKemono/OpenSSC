using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.General;

/// <summary>
/// A device-defined setting (spec §4.9 "general settings", sub-functions 0xD1 to 0xD4). The device
/// supplies its own title and summary, so these cover features OpenSSC has no name for, such as a
/// touch-panel switch. Generation 2: setting kind at offset 2, value at offset 3 (0x00 = on).
/// Generation 1: 0x01 at offset 2, value at offset 3 (0x01 = on).
/// </summary>
public sealed partial class GeneralSettingViewModel : FeatureViewModel
{
    private readonly SettingAddress _address;
    private readonly OnOffCoding _coding;
    private ProtocolMessage? _last;

    public GeneralSettingViewModel(FeatureContext context, byte subFunction)
        : base(context, FeatureSection.System, $"Device setting {subFunction - 0xD0}", Glyphs.AdvancedSettings)
    {
        _address = GeneralSettingCodec.Address(subFunction);
        _coding = context.IsGen2 ? OnOffCoding.ZeroIsOn : OnOffCoding.OneIsOn;
        Description = "A setting this device describes itself";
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

    protected override void OnMessage(ProtocolMessage m)
    {
        if (_address.IsCapability(m) && GeneralSettingCodec.DecodeCapability(m) is { } description)
        {
            if (description.Title is { } title)
            {
                Title = title;
                OnPropertyChanged(nameof(Title));
            }
            if (description.Summary is { } summary) Description = summary;
            IsList = description.Kind == GeneralSettingKind.List;
            IsExperimental = IsList;
            return;
        }
        if (!_address.IsParameter(m) || !m.HasBytes(4)) return;
        _last = m;
        if (Context.IsGen2 && m[2] == (byte)GeneralSettingKind.List) IsList = true;

        if (IsList)
        {
            // List entries are not described by the protocol; show them by position.
            for (int i = Options.Count; i <= Math.Max(m[3], (byte)3); i++) Options.Add(new ValueOption((byte)i, $"Option {i + 1}"));
            Selected = Options.Find(m[3]);
        }
        else if (OnOff.Decode(m[3], _coding) is { } on)
        {
            IsOn = on;
        }
        IsAvailable = true;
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
