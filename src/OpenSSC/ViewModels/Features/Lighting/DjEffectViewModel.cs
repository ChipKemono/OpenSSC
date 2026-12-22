using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Lighting;

/// <summary>
/// DJ effects (generation 2 table 2 party group, capabilities 0x70 and 0x73; spec §4.6, §5.11).
/// Choosing an effect only arms it; clicking the DJ pad plays it at that point. A click sends the
/// party extended set <c>7C 00 &lt;operation&gt; &lt;x&gt; &lt;y&gt;</c> twice: touch down (0x00)
/// when pressed and lift (0x01) at the same point when released (layout from the public protocol
/// headers). The pad deliberately sends no drag (move, 0x02) messages: a stream of them made a
/// ULT FIELD 7 cut out its audio while it re-applied the effect each time. The capability reply lists the effects the speaker
/// has; the status says whether DJ effects can be used right now, and why not.
/// <para>
/// No microphone is needed for DJ effects: the microphone belongs to karaoke, a separate feature.
/// </para>
/// </summary>
public sealed partial class DjEffectViewModel : FeatureViewModel
{
    private readonly SettingAddress _address = new(ControlTable.Table2, MessageGroups.Gen2Table2.Party, 0x00);
    private readonly SettingAddress _statusAddress;
    private ProtocolMessage? _last;
    private (byte X, byte Y) _lastPoint;

    public DjEffectViewModel(FeatureContext context)
        : base(context, FeatureSection.Lighting, "DJ effects", Glyphs.MusicNote)
    {
        Description = "Choose an effect, then tap or drag on the pad to play it";
        IsExperimental = true;
        byte statusSub = context.Capabilities.Has(ControlTable.Table2, 0x73) ? (byte)0x03 : (byte)0x00;
        _statusAddress = new SettingAddress(ControlTable.Table2, MessageGroups.Gen2Table2.Party, statusSub);
        foreach (var effect in SpeakerValues.DjEffects) Effects.Add(effect);
    }

    public static bool AppliesTo(FeatureContext c) => c.IsGen2 && c.Supports(ControlTable.Table2, 0x70, 0x73);

    public ObservableCollection<ValueOption> Effects { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEffect), nameof(PadHint))]
    private ValueOption? _selectedEffect;

    /// <summary>True while a finger (or the mouse) is down on the pad.</summary>
    [ObservableProperty] private bool _isPadActive;

    public bool HasEffect => SelectedEffect is { Code: not SpeakerValues.DjOff };

    public string PadHint => SelectedEffect is { } effect && SpeakerValues.IsSampler(effect.Code)
        ? "Click to play the sample"
        : "Click where the effect should be: left to right and bottom to top";

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(_address.Table, _address.Build(Operation.CapabilityQuery));
        yield return new(_statusAddress.Table, _statusAddress.Build(Operation.StatusQuery));
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (_address.IsCapability(message) && message.ByteAt(2) is { } count && count > 0 && message.HasBytes(3 + count))
        {
            // [71, 00, count, effects…, band count, band steps]: offer only the effects the speaker lists.
            var listed = message.Payload.Skip(3).Take(count).ToHashSet();
            if (!listed.Any(code => SpeakerValues.DjEffects.Find(code) is not null)) return;
            listed.Add(SpeakerValues.DjOff);
            var keep = SelectedEffect;
            ApplySilently(() =>
            {
                Effects.Clear();
                foreach (var effect in SpeakerValues.DjEffects.Where(e => listed.Contains(e.Code))) Effects.Add(effect);
                SelectedEffect = keep is null ? null : Effects.Find(keep.Code) ?? keep;
            });
        }
        else if (_statusAddress.IsStatus(message) && message.HasBytes(3))
        {
            // Availability at offset 2; the variant with reasons lists them from offset 4 (count, codes).
            string? reason = null;
            if (_statusAddress.SubFunction == 0x03 && message.ByteAt(4) is { } n && n > 0 && message.ByteAt(5) is { } code)
                reason = SpeakerValues.PartyDisabledReason(code);
            ApplyAvailability(message[2], reason is null ? "DJ effects can't be used right now" : $"Unavailable while {reason} is on");
            if (!IsEnabled) IsPadActive = false;
        }
        else if (_address.IsParameter(message) && message.ByteAt(2) is { } effectCode)
        {
            _last = message;
            var effect = Effects.Find(effectCode);
            if (effect is null)
            {
                effect = new ValueOption(effectCode, SpeakerValues.DjEffects.LabelFor(effectCode));
                Effects.Add(effect);
            }
            if (_address.IsNotification(message) && SelectedEffect is not null && SelectedEffect.Code != effectCode)
                RaiseModeChanged(Glyphs.MusicNote, effectCode == SpeakerValues.DjOff ? "DJ effects off" : $"DJ · {effect.Label}");
            SelectedEffect = effect;
            IsAvailable = true;
        }
    }

    partial void OnSelectedEffectChanged(ValueOption? value)
    {
        if (IsApplyingDeviceState || value is null) return;
        // Keep the custom-EQ band levels the speaker reported; only the effect byte changes.
        byte[] payload = _last is not null ? _address.ToSet(_last) : _address.Build(Operation.ParameterSet, 0x00);
        payload[2] = value.Code;
        Send(_address.Table, payload);
    }

    /// <summary>Pressed on the pad. Coordinates run from 0 (left, top) to 1 (right, bottom).</summary>
    public void PadPressed(double x, double y)
    {
        if (!HasEffect || !IsEnabled || IsPadActive) return;
        IsPadActive = true;
        _lastPoint = ToBytes(x, y);
        SendPad(SpeakerValues.PadDown, _lastPoint);
    }

    /// <summary>Released: lifts at the point that was pressed, wherever the pointer is now.</summary>
    public void PadReleased()
    {
        if (!IsPadActive) return;
        IsPadActive = false;
        SendPad(SpeakerValues.PadUp, _lastPoint);
    }

    /// <summary>
    /// The pad's horizontal axis runs left to right and its vertical axis bottom to top, each as a
    /// full byte (the protocol gives no narrower range).
    /// </summary>
    private static (byte X, byte Y) ToBytes(double x, double y) =>
        ((byte)Math.Round(Math.Clamp(x, 0, 1) * 255), (byte)Math.Round((1 - Math.Clamp(y, 0, 1)) * 255));

    private void SendPad(byte operation, (byte X, byte Y) point) =>
        Send(_address.Table, _address.Build(Operation.ExtendedSet, operation, point.X, point.Y));
}
