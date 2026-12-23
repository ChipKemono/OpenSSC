using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Sound;

/// <summary>
/// Sound-effect selection (generation 2, EQ sub-function 0x30, capability 0x54). On the ULT
/// series this is the ULT button: off, ULT 1, ULT 2 and Custom. Confirmed on a ULT FIELD 7.
/// </summary>
public sealed partial class SoundEffectViewModel : FeatureViewModel
{
    private static readonly SettingAddress Address = new(ControlTable.Table1, MessageGroups.Gen2Table1.Equalizer, 0x30);
    private readonly bool _ultNames;

    public SoundEffectViewModel(FeatureContext context)
        : base(context, FeatureSection.Sound, "Sound mode", Glyphs.Equalizer)
    {
        _ultNames = HasUltNames(context);
        Title = TitleFor(context);
        Description = _ultNames ? "Deep bass, punchy bass, or your own equaliser curve" : "Choose a sound effect";

        // Speakers confirmed so far offer off, the two bass modes and (with a custom EQ) Custom.
        var codes = new List<byte> { 0x00, 0x02, 0x03 };
        if (context.Supports(ControlTable.Table1, 0x55)) codes.Add(EqualizerValues.SoundEffectCustom);
        foreach (var code in codes) Options.Add(new ValueOption(code, EqualizerValues.SoundEffectName(code, _ultNames)));
    }

    private static bool HasUltNames(FeatureContext context) =>
        context.Identity.Series == CommonValues.HighPowerBassSeries || context.DeviceName.Contains("ULT", StringComparison.OrdinalIgnoreCase);

    /// <summary>What this card is called on a device, for other cards that refer to it.</summary>
    public static string TitleFor(FeatureContext context) => HasUltNames(context) ? "ULT mode" : "Sound mode";

    public ObservableCollection<ValueOption> Options { get; } = new();

    [ObservableProperty] private ValueOption? _selected;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(Address.Table, Address.Build(Operation.CapabilityQuery));
        yield return new(Address.Table, Address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        // A capability reply listing the effects replaces the defaults when every code is plausible.
        if (Address.IsCapability(message) && message.HasBytes(3) && message.Length == 3 + message[2] && message[2] is > 0 and < 16)
        {
            var keep = Selected?.Code;
            Options.Clear();
            foreach (var code in message.Payload.Skip(3))
                Options.Add(new ValueOption(code, EqualizerValues.SoundEffectName(code, _ultNames)));
            Selected = keep is { } k ? Options.Find(k) : null;
            return;
        }
        if (!Address.IsParameter(message) || !message.HasBytes(3)) return;

        var previous = Selected;
        var option = Options.Find(message[2]);
        if (option is null)
        {
            option = new ValueOption(message[2], EqualizerValues.SoundEffectName(message[2], _ultNames));
            Options.Add(option);
        }
        Selected = option;
        IsAvailable = true;

        if (Address.IsNotification(message) && previous is not null && previous.Code != option.Code)
            RaiseModeChanged(Glyphs.Speaker, option.Label);
    }

    partial void OnSelectedChanged(ValueOption? value)
    {
        if (!IsApplyingDeviceState && value is not null)
            Send(Address.Table, Address.Build(Operation.ParameterSet, value.Code));
    }
}
