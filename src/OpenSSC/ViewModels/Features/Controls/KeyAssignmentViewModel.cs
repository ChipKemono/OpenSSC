using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Controls;

/// <summary>One assignable button or touch sensor.</summary>
public sealed partial class KeyViewModel : ObservableObject
{
    private readonly Action _changed;

    public KeyViewModel(string label, IEnumerable<ValueOption> options, Action changed)
    {
        Label = label;
        Options = new ObservableCollection<ValueOption>(options);
        _changed = changed;
    }

    public string Label { get; }
    public ObservableCollection<ValueOption> Options { get; }

    [ObservableProperty] private ValueOption? _selected;
    [ObservableProperty] private bool _isEnabled = true;

    internal bool Silent { get; set; }

    partial void OnSelectedChanged(ValueOption? value)
    {
        if (!Silent && value is not null) _changed();
    }
}

/// <summary>
/// What each button or touch sensor does (spec §4.9 "key assignment"). From offset 2: a count,
/// then one preset code per key. Generation 2 uses system sub-function 0x03 (or 0x0E with limits),
/// generation 1 uses 0x06. The status gives one availability byte per key.
/// </summary>
public sealed class KeyAssignmentViewModel : FeatureViewModel
{
    private readonly SettingAddress _address;
    private ProtocolMessage? _last, _lastStatus;

    public KeyAssignmentViewModel(FeatureContext context)
        : base(context, FeatureSection.Controls, "Buttons and touch controls", Glyphs.Touch)
    {
        Description = "Choose what each control does";
        IsExperimental = true;
        byte sub = context.IsGen2
            ? context.FirstSupported(ControlTable.Table1, 0xFE) is not null ? (byte)0x0E : (byte)0x03
            : (byte)0x06;
        _address = new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.System, sub);
    }

    public static bool AppliesTo(FeatureContext c) =>
        c.IsGen2 ? c.Supports(ControlTable.Table1, 0xF3, 0xFE) : c.Supports(ControlTable.Table1, 0xF6);

    public ObservableCollection<KeyViewModel> Keys { get; } = new();

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        if (Context.IsGen2) yield return new(_address.Table, _address.Build(Operation.StatusQuery));
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (_address.IsStatus(message) && message.HasBytes(3))
        {
            _lastStatus = message;
            ApplyStatus();
            return;
        }
        if (!_address.IsParameter(message) || !message.HasBytes(3)) return;
        int count = message[2];
        if (count is 0 or > 8 || !message.HasBytes(3 + count)) return;
        _last = message;

        if (Keys.Count != count)
        {
            Keys.Clear();
            for (int i = 0; i < count; i++) Keys.Add(new KeyViewModel(KeyLabel(i, count), BaseOptions(), Write));
        }
        for (int i = 0; i < count; i++)
        {
            var key = Keys[i];
            byte code = message[3 + i];
            var option = key.Options.Find(code);
            if (option is null)
            {
                option = new ValueOption(code, ControlValues.KeyPresetName(code, Context.IsGen2));
                key.Options.Insert(key.Options.Count - 1, option);
            }
            key.Silent = true;
            key.Selected = option;
            key.Silent = false;
        }
        ApplyStatus();
        IsAvailable = true;
    }

    /// <summary>Which keys can be changed. The first status arrives before the device has said which keys there are.</summary>
    private void ApplyStatus()
    {
        if (_lastStatus is not { } status) return;
        for (int i = 0; i < Keys.Count && 2 + i < status.Length; i++) Keys[i].IsEnabled = status[2 + i] == 0x00;
    }

    private IEnumerable<ValueOption> BaseOptions() =>
        ControlValues.CommonKeyPresets(Context.IsGen2).Select(c => new ValueOption(c, ControlValues.KeyPresetName(c, Context.IsGen2)));

    private string KeyLabel(int index, int count)
    {
        bool earbuds = Context.Model?.Category == DeviceCategory.Earbuds;
        return (count, index, earbuds) switch
        {
            (2, 0, true) => "Left earbud",
            (2, 1, true) => "Right earbud",
            (2, 0, false) => "Left",
            (2, 1, false) => "Right",
            (1, _, _) => Context.IsSpeaker ? "Button" : "Custom button",
            _ => $"Control {index + 1}",
        };
    }

    private void Write()
    {
        if (IsApplyingDeviceState || _last is null) return;
        var payload = _address.ToSet(_last);
        for (int i = 0; i < Keys.Count; i++)
            if (Keys[i].Selected is { } option) payload[3 + i] = option.Code;
        Send(_address.Table, payload);
    }
}
