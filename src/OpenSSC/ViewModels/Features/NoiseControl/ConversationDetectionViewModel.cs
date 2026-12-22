using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;
using System.Collections.ObjectModel;

namespace OpenSSC.ViewModels.Features.NoiseControl;

/// <summary>
/// Conversation detection: when the wearer starts talking, playback pauses and ambient sound
/// comes through (spec §4.9). Generation 2 uses system sub-function 0x02 or 0x0C; generation 1
/// uses 0x05. The extended parameter carries sensitivity, voice emphasis and the return time-out.
/// <para>
/// Generation 1 sends two kinds of parameter message for 0x05, told apart by the byte at offset 2:
/// 0x00 (reply) or 0x01 (notification) carry the on/off state, while 0x02 carries the separate
/// "preview" switch (public WH-1000XM4 traffic and protocol headers). Reading the preview message as
/// the main state made the switch turn itself off after every change.
/// </para>
/// </summary>
public sealed partial class ConversationDetectionViewModel : FeatureViewModel
{
    private readonly SettingAddress _address;
    private readonly bool _hasVoiceEmphasisField;
    private readonly OnOffCoding _coding;
    private ProtocolMessage? _lastParameter;
    private ProtocolMessage? _lastExtended;

    public ConversationDetectionViewModel(FeatureContext context)
        : base(context, FeatureSection.NoiseControl, "Speak-to-Chat", Glyphs.Conversation)
    {
        Description = "Pauses music and lets voices through when you start talking";
        byte sub = context.IsGen2
            ? context.FirstSupported(ControlTable.Table1, 0xFC) is not null ? (byte)0x0C : (byte)0x02
            : (byte)0x05;
        _address = new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.System, sub);
        _hasVoiceEmphasisField = sub != 0x0C;
        _coding = context.IsGen2 ? OnOffCoding.ZeroIsOn : OnOffCoding.OneIsOn;
        foreach (byte code in new byte[] { 0x00, 0x01, 0x02, 0x03 })
            Timeouts.Add(new ValueOption(code, ControlValues.ConversationTimeoutName(code)));
    }

    public static bool AppliesTo(FeatureContext c) =>
        c.IsGen2 ? c.Supports(ControlTable.Table1, 0xF2, 0xFC) : c.Supports(ControlTable.Table1, 0xF5);

    public IReadOnlyList<ValueOption> Sensitivities => ControlValues.ConversationSensitivities;
    public ObservableCollection<ValueOption> Timeouts { get; } = new();

    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private ValueOption? _selectedSensitivity;
    [ObservableProperty] private ValueOption? _selectedTimeout;
    [ObservableProperty] private bool _voiceEmphasis;
    [ObservableProperty] private bool _hasDetails;
    [ObservableProperty] private bool _hasVoiceEmphasis;

    /// <summary>Generation-1 layouts put a fixed byte before each value.</summary>
    private int ValueBase => Context.IsGen2 ? 2 : 3;

    /// <summary>Generation 1: parameter type 0x02 is the preview switch, not the feature itself.</summary>
    private const byte Gen1PreviewParameter = 0x02;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        if (Context.IsGen2 && _address.SubFunction == 0x02)
            yield return new(_address.Table, _address.Build(Operation.CapabilityQuery));
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
        yield return new(_address.Table, _address.Build(Operation.ExtendedQuery));
    }

    protected override void OnMessage(ProtocolMessage m)
    {
        if (_address.IsCapability(m) && m.HasBytes(6))
        {
            // Durations for short, standard and long (units not documented; probably seconds).
            for (int i = 0; i < 3; i++)
                Timeouts[i] = new ValueOption((byte)i, $"{ControlValues.ConversationTimeoutName((byte)i)} ({m[3 + i]})");
        }
        else if (_address.IsParameter(m) && !(!Context.IsGen2 && m.ByteAt(2) == Gen1PreviewParameter) &&
                 m.ByteAt(ValueBase) is { } value && OnOff.Decode(value, _coding) is { } on)
        {
            _lastParameter = m;
            IsOn = on;
            IsAvailable = true;
        }
        else if (_address.IsExtended(m) && m.HasBytes(ValueBase + 2))
        {
            _lastExtended = m;
            int at = ValueBase;
            SelectedSensitivity = Sensitivities.Find(m[at]);
            if (_hasVoiceEmphasisField && m.ByteAt(at + 2) is { } timeout)
            {
                VoiceEmphasis = OnOff.Decode(m[at + 1], _coding) ?? false;
                HasVoiceEmphasis = true;
                SelectedTimeout = Timeouts.Find(timeout);
            }
            else
            {
                SelectedTimeout = Timeouts.Find(m[at + 1]);
            }
            HasDetails = true;
        }
    }

    partial void OnIsOnChanged(bool value)
    {
        if (IsApplyingDeviceState || _lastParameter is null) return;
        var payload = _address.ToSet(_lastParameter);
        if (!Context.IsGen2) payload[2] = 0x01; // generation-1 sets carry 0x01 (the on/off parameter) before the value
        payload[ValueBase] = OnOff.Encode(value, _coding);
        Send(_address.Table, payload);
    }

    partial void OnSelectedSensitivityChanged(ValueOption? value) => WriteExtended(0, value?.Code);
    partial void OnVoiceEmphasisChanged(bool value) => WriteExtended(1, OnOff.Encode(value, _coding));
    partial void OnSelectedTimeoutChanged(ValueOption? value) => WriteExtended(_hasVoiceEmphasisField ? 2 : 1, value?.Code);

    private void WriteExtended(int field, byte? value)
    {
        if (IsApplyingDeviceState || value is null || _lastExtended is null) return;
        var payload = _address.ToSet(_lastExtended);
        int at = ValueBase + field;
        if (at >= payload.Length) return;
        payload[at] = value.Value;
        Send(_address.Table, payload);
    }
}
