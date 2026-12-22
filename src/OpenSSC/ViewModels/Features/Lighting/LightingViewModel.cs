using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Lighting;

/// <summary>
/// Speaker lights (generation 2 table 2 system sub-function 0x0E, capability 0xFC; confirmed on a
/// ULT FIELD 7). The capability reply lists the modes the speaker offers; mode 0x00 is lights off.
/// </summary>
public sealed partial class LightingViewModel : FeatureViewModel
{
    private static readonly SettingAddress Address = new(ControlTable.Table2, MessageGroups.Gen2Table2.System, 0x0E);
    private byte _lastMode = 0x02;

    public LightingViewModel(FeatureContext context)
        : base(context, FeatureSection.Lighting, "Lights", Glyphs.Lightbulb)
    {
        Description = "Turn the lights on or off and choose a light mode";
        foreach (var mode in SpeakerValues.LightingModes) Modes.Add(mode);
    }

    public static bool AppliesTo(FeatureContext c) => c.IsGen2 && c.Supports(ControlTable.Table2, 0xFC);

    public ObservableCollection<ValueOption> Modes { get; } = new();

    [ObservableProperty] private bool _lightsOn;
    [ObservableProperty] private ValueOption? _selectedMode;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(Address.Table, Address.Build(Operation.CapabilityQuery));
        yield return new(Address.Table, Address.Build(Operation.StatusQuery));
        yield return new(Address.Table, Address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (Address.IsCapability(message) && message.HasBytes(3) && message.HasBytes(3 + message[2]))
        {
            var supported = message.Payload.Skip(3).Take(message[2]).Where(code => code != SpeakerValues.LightsOff).ToList();
            if (supported.Count == 0) return;
            var keep = SelectedMode?.Code;
            Modes.Clear();
            foreach (var code in supported) Modes.Add(SpeakerValues.LightingModes.Find(code) ?? new ValueOption(code, $"Mode {code}"));
            SelectedMode = keep is { } k ? Modes.Find(k) : null;
        }
        else if (Address.IsStatus(message) && message.HasBytes(3))
        {
            ApplyAvailability(message[2]);
        }
        else if (Address.IsParameter(message) && message.HasBytes(3))
        {
            byte previous = IsAvailable ? (LightsOn ? SelectedMode?.Code ?? 0 : (byte)0) : (byte)0xFF;
            byte mode = message[2];
            LightsOn = mode != SpeakerValues.LightsOff;
            if (LightsOn)
            {
                _lastMode = mode;
                var option = Modes.Find(mode);
                if (option is null)
                {
                    option = SpeakerValues.LightingModes.Find(mode) ?? new ValueOption(mode, $"Mode {mode}");
                    Modes.Add(option);
                }
                SelectedMode = option;
            }
            IsAvailable = true;

            if (Address.IsNotification(message) && previous != 0xFF && previous != mode)
                RaiseModeChanged(Glyphs.Lightbulb, LightsOn ? $"Lights · {SelectedMode?.Label}" : "Lights off");
        }
    }

    partial void OnLightsOnChanged(bool value)
    {
        if (IsApplyingDeviceState) return;
        byte mode = SpeakerValues.LightsOff;
        if (value)
        {
            var option = SelectedMode ?? Modes.Find(_lastMode) ?? Modes.FirstOrDefault();
            ApplySilently(() => SelectedMode = option);
            mode = option?.Code ?? _lastMode;
        }
        Send(Address.Table, Address.Build(Operation.ParameterSet, mode));
    }

    partial void OnSelectedModeChanged(ValueOption? value)
    {
        if (IsApplyingDeviceState || value is null) return;
        _lastMode = value.Code;
        if (!LightsOn) ApplySilently(() => LightsOn = true);
        Send(Address.Table, Address.Build(Operation.ParameterSet, value.Code));
    }
}
