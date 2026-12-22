using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Power;

/// <summary>
/// Automatic power-off (spec §4.9 and §5.6). Generation 2: power-group parameter, sub-function
/// 0x04 (timer) or 0x05 (timer with wear detection), carrying the current choice and the last
/// timer used. Generation 1: system parameter, sub-function 0x04, with the choice at offset 3.
/// </summary>
public sealed partial class AutoPowerOffViewModel : FeatureViewModel
{
    private readonly SettingAddress _address;
    private ProtocolMessage? _last;

    public AutoPowerOffViewModel(FeatureContext context)
        : base(context, FeatureSection.Power, "Automatic power off", Glyphs.Timer)
    {
        Description = "Turns off to save battery when not in use";
        if (context.IsGen2)
        {
            bool wear = context.Capabilities.Has(ControlTable.Table1, 0x25);
            _address = new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.Power, wear ? (byte)0x05 : (byte)0x04);
            foreach (var option in PowerValues.AutoPowerOffOptions(true, wear)) Options.Add(option);
        }
        else
        {
            _address = new SettingAddress(ControlTable.Table1, MessageGroups.Gen1Table1.System, 0x04);
            foreach (var option in PowerValues.AutoPowerOffOptions(false, false)) Options.Add(option);
        }
    }

    public static bool AppliesTo(FeatureContext c) =>
        c.IsGen2 ? c.Supports(ControlTable.Table1, 0x24, 0x25) : c.Supports(ControlTable.Table1, 0xF4);

    public ObservableCollection<ValueOption> Options { get; } = new();

    [ObservableProperty] private ValueOption? _selected;

    private int ChoiceOffset => Context.IsGen2 ? 2 : 3;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (!_address.IsParameter(message) || message.ByteAt(ChoiceOffset) is not { } code) return;
        _last = message;
        var option = Options.Find(code);
        if (option is null)
        {
            option = new ValueOption(code, PowerValues.AutoPowerOffName(code));
            Options.Add(option);
        }
        Selected = option;
        IsAvailable = true;
    }

    partial void OnSelectedChanged(ValueOption? value)
    {
        if (IsApplyingDeviceState || value is null || _last is null) return;
        var payload = _address.ToSet(_last);
        payload[ChoiceOffset] = value.Code;
        // Generation 2 also remembers the last timer, so "never" can return to it.
        if (Context.IsGen2 && payload.Length > 3 && PowerValues.IsTimer(value.Code)) payload[3] = value.Code;
        Send(_address.Table, payload);
    }
}
