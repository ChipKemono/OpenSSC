using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Generic;

/// <summary>
/// Shared behaviour of definition-driven settings. Changes are written by taking the last parameter
/// message the device sent, turning it into a set and editing only the value byte, so any fields
/// whose meaning is not documented go back exactly as the device reported them.
/// </summary>
public abstract class GenericSettingViewModel : FeatureViewModel
{
    private ProtocolMessage? _last;

    protected GenericSettingViewModel(FeatureContext context, SettingDefinition definition)
        : base(context, definition.Section, definition.Title, definition.Glyph)
    {
        Definition = definition;
        Description = definition.Description;
        IsExperimental = definition.Experimental;
    }

    public SettingDefinition Definition { get; }
    protected SettingAddress Address => Definition.Address;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        if (Definition.QueryStatus && Context.IsGen2)
            yield return new(Address.Table, Address.Build(Operation.StatusQuery));
        yield return new(Address.Table, Address.Build(Operation.ParameterQuery, Definition.QuerySuffix));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (Address.IsStatus(message) && message.HasBytes(3))
        {
            string? reason = message.ByteAt(3) is { } why ? Definition.UnavailableReason?.Invoke(why) : null;
            ApplyAvailability(message[2], reason is null ? null : $"Unavailable while {reason} is on");
            return;
        }
        if (!Address.IsParameter(message) || ValueIndex(message) is not { } index) return;
        // A query suffix (detail byte) must match too, so sibling details of the same sub-function are ignored.
        for (int i = 0; i < Definition.QuerySuffix.Length; i++)
            if (message.ByteAt(2 + i) != Definition.QuerySuffix[i]) return;

        _last = message;
        ApplyValue(message[index]);
        IsAvailable = true;
    }

    private int? ValueIndex(ProtocolMessage message)
    {
        int index = Definition.ValueOffset >= 0 ? Definition.ValueOffset : message.Length + Definition.ValueOffset;
        return index >= 2 && index < message.Length ? index : null;
    }

    /// <summary>Shows a value the device reported.</summary>
    protected abstract void ApplyValue(byte value);

    /// <summary>Writes a new value, keeping every other byte of the last report.</summary>
    protected void Write(byte value)
    {
        if (_last is null || ValueIndex(_last) is not { } index) return;
        var payload = Address.ToSet(_last);
        payload[index] = value;
        Send(Address.Table, payload);
    }
}

/// <summary>An on/off setting.</summary>
public sealed partial class ToggleSettingViewModel(FeatureContext context, SettingDefinition definition)
    : GenericSettingViewModel(context, definition)
{
    [ObservableProperty] private bool _isOn;

    protected override void ApplyValue(byte value)
    {
        if (OnOff.Decode(value, Definition.Coding) is { } on) IsOn = on;
    }

    partial void OnIsOnChanged(bool value)
    {
        if (!IsApplyingDeviceState) Write(OnOff.Encode(value, Definition.Coding));
    }
}

/// <summary>A setting with a list of choices.</summary>
public sealed partial class ChoiceSettingViewModel : GenericSettingViewModel
{
    public ChoiceSettingViewModel(FeatureContext context, SettingDefinition definition) : base(context, definition)
    {
        Options = new ObservableCollection<ValueOption>(definition.Options ?? []);
    }

    public ObservableCollection<ValueOption> Options { get; }

    [ObservableProperty] private ValueOption? _selected;

    protected override void ApplyValue(byte value)
    {
        var option = Options.Find(value);
        if (option is null)
        {
            // Keep codes we have no name for selectable, so the control always shows the truth.
            option = new ValueOption(value, Options.LabelFor(value));
            Options.Add(option);
        }
        Selected = option;
    }

    partial void OnSelectedChanged(ValueOption? value)
    {
        if (!IsApplyingDeviceState && value is not null) Write(value.Code);
    }
}
