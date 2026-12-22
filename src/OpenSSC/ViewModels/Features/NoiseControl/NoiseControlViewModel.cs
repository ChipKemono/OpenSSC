using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.NoiseControl;

/// <summary>One choice in the noise-control mode selector.</summary>
public sealed record NoiseModeOption(NoiseMode Mode, string Label, string Glyph);

/// <summary>
/// Noise cancelling and ambient sound (spec §4.9). The layout is the one the device declared
/// through its capability list; the codec handles all documented layouts of both generations,
/// and the view shows only the controls the layout has.
/// </summary>
public sealed partial class NoiseControlViewModel : FeatureViewModel
{
    private readonly byte _layout;
    private readonly Debouncer _levelWrite;
    private ProtocolMessage? _last;

    public NoiseControlViewModel(FeatureContext context)
        : base(context, FeatureSection.NoiseControl, "Noise control", Glyphs.Ambient)
    {
        Description = "Block out the world, let it in, or turn both off";
        _layout = ChooseLayout(context);
        IsExperimental = context.IsGen2 && _layout != 0x17;
        _levelWrite = Debounce(TimeSpan.FromMilliseconds(250), () => Write(new NoiseControlRequest(Mode, VoiceFocus, AmbientLevel)));
    }

    /// <summary>The richest layout the device declares; when it declared nothing, the most common one.</summary>
    private static byte ChooseLayout(FeatureContext context)
    {
        if (context.IsGen2)
        {
            foreach (byte capability in new byte[] { 0x6D, 0x6C, 0x6B, 0x6A, 0x65, 0x64, 0x67, 0x66, 0x61 })
                if (context.Capabilities.Has(ControlTable.Table1, capability))
                    return NoiseControlCodec.Gen2LayoutFor(capability)!.Value;
            return 0x17;
        }
        foreach (byte capability in new byte[] { 0x62, 0x61, 0x63 })
            if (context.Capabilities.Has(ControlTable.Table1, capability))
                return NoiseControlCodec.Gen1LayoutFor(capability)!.Value;
        return 0x02;
    }

    public static bool AppliesTo(FeatureContext context) => context.IsGen2
        ? context.Supports(ControlTable.Table1, 0x61, 0x64, 0x65, 0x66, 0x67, 0x6A, 0x6B, 0x6C, 0x6D)
        : context.Supports(ControlTable.Table1, 0x61, 0x62, 0x63);

    public ObservableCollection<NoiseModeOption> Modes { get; } = new();
    public IReadOnlyList<ValueOption> Strengths => NoiseControlValues.Gen2Strengths;
    public IReadOnlyList<ValueOption> AdaptationSensitivities => NoiseControlValues.AdaptationSensitivities;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAmbient), nameof(IsNoiseCancelling))]
    private NoiseMode _mode;

    [ObservableProperty] private NoiseModeOption? _selectedMode;
    [ObservableProperty] private int _ambientLevel = 10;
    [ObservableProperty] private int _ambientLevelMaximum = 20;
    [ObservableProperty] private bool _voiceFocus;
    [ObservableProperty] private ValueOption? _selectedStrength;
    [ObservableProperty] private bool _adaptationOn;
    [ObservableProperty] private ValueOption? _selectedSensitivity;

    [ObservableProperty] private bool _hasAmbientLevel;
    [ObservableProperty] private bool _hasVoiceFocus;
    [ObservableProperty] private bool _hasStrength;
    [ObservableProperty] private bool _hasAdaptation;
    [ObservableProperty] private bool _isChanging;

    public bool IsAmbient => Mode == NoiseMode.Ambient;
    public bool IsNoiseCancelling => Mode == NoiseMode.NoiseCancelling;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(ControlTable.Table1, NoiseControlCodec.Query(_layout));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (!NoiseControlCodec.IsParameter(message) || message.SubFunction != _layout) return;
        if (NoiseControlCodec.Decode(message, Context.Generation) is not { } state) return;

        var previous = IsAvailable ? Mode : (NoiseMode?)null;
        _last = message;
        BuildModes(state.Features);
        HasAmbientLevel = state.Features.HasFlag(NoiseFeatures.AmbientLevel);
        HasVoiceFocus = state.Features.HasFlag(NoiseFeatures.VoiceFocus);
        HasStrength = state.Features.HasFlag(NoiseFeatures.Strength);
        HasAdaptation = state.Features.HasFlag(NoiseFeatures.Adaptation);

        Mode = state.Mode;
        SelectedMode = Modes.FirstOrDefault(o => o.Mode == state.Mode);
        VoiceFocus = state.VoiceFocus;
        if (state.AmbientLevel > 20) AmbientLevelMaximum = 255;
        if (state.AmbientLevel > 0 && !_levelWrite.IsPending) AmbientLevel = state.AmbientLevel; // the user is moving the slider
        if (state.Strength is { } strength) SelectedStrength = Strengths.Find(strength) ?? new ValueOption(strength, Strengths.LabelFor(strength));
        if (state.AdaptationState is { } adaptation) AdaptationOn = adaptation != NoiseControlValues.AdaptationOff;
        if (state.AdaptationSensitivity is { } sensitivity) SelectedSensitivity = AdaptationSensitivities.Find(sensitivity);
        IsChanging = state.ChangeInProgress;
        IsAvailable = true;

        if (message.Id == NoiseControlCodec.ParameterNotifyId && previous is { } was && was != state.Mode)
            RaiseModeChanged(Glyphs.Headphones, SelectedMode?.Label ?? "Noise control");
    }

    private void BuildModes(NoiseFeatures features)
    {
        if (Modes.Count > 0) return;
        if (features.HasFlag(NoiseFeatures.NoiseCancelling)) Modes.Add(new(NoiseMode.NoiseCancelling, "Noise cancelling", Glyphs.Headphones));
        if (features.HasFlag(NoiseFeatures.Ambient)) Modes.Add(new(NoiseMode.Ambient, "Ambient sound", Glyphs.Ambient));
        Modes.Add(new(NoiseMode.Off, "Off", Glyphs.Power));
    }

    partial void OnSelectedModeChanged(NoiseModeOption? value)
    {
        if (IsApplyingDeviceState || value is null) return;
        Mode = value.Mode;
        Write(new NoiseControlRequest(value.Mode, VoiceFocus, AmbientLevel));
    }

    partial void OnAmbientLevelChanged(int value)
    {
        if (!IsApplyingDeviceState) _levelWrite.Trigger();
    }

    partial void OnVoiceFocusChanged(bool value)
    {
        if (!IsApplyingDeviceState) Write(new NoiseControlRequest(Mode, value, AmbientLevel));
    }

    partial void OnSelectedStrengthChanged(ValueOption? value)
    {
        if (!IsApplyingDeviceState && value is not null)
            Write(new NoiseControlRequest(Mode == NoiseMode.Off ? Mode : NoiseMode.NoiseCancelling, VoiceFocus, AmbientLevel, Strength: value.Code));
    }

    partial void OnAdaptationOnChanged(bool value)
    {
        if (!IsApplyingDeviceState)
            Write(new NoiseControlRequest(Mode, AdaptationState: value ? NoiseControlValues.AdaptationOn : NoiseControlValues.AdaptationOff));
    }

    partial void OnSelectedSensitivityChanged(ValueOption? value)
    {
        if (!IsApplyingDeviceState && value is not null)
            Write(new NoiseControlRequest(Mode, AdaptationSensitivity: value.Code));
    }

    private void Write(NoiseControlRequest request)
    {
        if (_last is null) return;
        Send(ControlTable.Table1, NoiseControlCodec.Encode(_last, Context.Generation, request));
    }
}
