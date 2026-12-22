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
        : base(context, definition.Section, TitleOf(context, definition), definition.Glyph)
    {
        Definition = definition;
        Description = context.IsSpeaker && definition.SpeakerDescription is { } speaker ? speaker : definition.Description;
        IsExperimental = definition.Experimental;
    }

    private static string TitleOf(FeatureContext context, SettingDefinition definition) =>
        definition.TitleFor?.Invoke(context)
        ?? (context.IsSpeaker && definition.SpeakerTitle is { } speaker ? speaker : definition.Title);

    public SettingDefinition Definition { get; }
    protected SettingAddress Address => Definition.Address;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        if (Definition.OptionsFromCapability)
            yield return new(Address.Table, Address.Build(Operation.CapabilityQuery));
        if (Definition.QueryStatus && Context.IsGen2)
            yield return new(Address.Table, Address.Build(Operation.StatusQuery));
        yield return new(Address.Table, Address.Build(Operation.ParameterQuery, Definition.QuerySuffix));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (Definition.TitleFromMessage?.Invoke(message) is { } title && title != Title)
        {
            Title = title;
            OnPropertyChanged(nameof(Title));
        }
        if (Address.IsCapability(message))
        {
            ApplyCapability(message);
            return;
        }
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

    /// <summary>The setting's capability reply (only queried when the definition asks for it).</summary>
    protected virtual void ApplyCapability(ProtocolMessage message) { }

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
        var options = (definition.Options ?? []).AsEnumerable();
        if (definition.ModelOptions?.Invoke(context.Model) is { Count: > 0 } supported)
            options = options.Where(o => supported.Contains(o.Code));
        Options = new ObservableCollection<ValueOption>(options);
    }

    /// <summary>
    /// A capability reply that lists the supported codes: <c>[id, sub, count, codes…]</c>. Only
    /// those are offered, plus the current value, so the list matches what the device has.
    /// </summary>
    protected override void ApplyCapability(ProtocolMessage message)
    {
        if (!Definition.OptionsFromCapability || message.ByteAt(2) is not { } count || count == 0 || !message.HasBytes(3 + count)) return;
        var supported = message.Payload.Skip(3).Take(count).ToHashSet();
        // A model whose inputs are confirmed on hardware keeps to that list.
        if (Definition.ModelOptions?.Invoke(Context.Model) is { Count: > 0 } confirmed) supported.IntersectWith(confirmed);
        var all = Definition.Options ?? [];
        // A list of codes this setting has never heard of is probably a different layout: ignore it.
        if (!supported.Any(code => all.Any(o => o.Code == code))) return;

        var keep = Selected;
        ApplySilently(() =>
        {
            Options.Clear();
            foreach (var option in all.Where(o => supported.Contains(o.Code))) Options.Add(option);
            foreach (byte code in supported.Where(c => all.All(o => o.Code != c))) Options.Add(new ValueOption(code, all.LabelFor(code)));
            if (keep is not null && Options.Find(keep.Code) is null) Options.Add(keep);
            Selected = keep is null ? null : Options.Find(keep.Code);
        });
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
