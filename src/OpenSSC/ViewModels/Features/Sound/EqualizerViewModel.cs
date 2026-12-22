using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Sound;

/// <summary>
/// Preset equaliser with optional user bands, both generations (spec §4.9 and §5.4). The
/// sub-function depends on the variant the device declares: generation 2 uses 0x00 (adjustable),
/// 0x02 (fixed presets), 0x03 (with high-power bass mode) or 0x04 (with unavailability reasons);
/// generation 1 uses 0x01 (adjustable) or 0x03 (fixed presets).
/// </summary>
public sealed partial class EqualizerViewModel : FeatureViewModel
{
    private readonly byte _subFunction;
    private readonly Debouncer _write;
    private int _rawCentre = 10;
    private int _rawMax = 20;
    private int? _reportedSteps;
    private bool _devicePresetList;
    private byte _editedPreset = EqualizerValues.PresetCustom;

    public EqualizerViewModel(FeatureContext context)
        : base(context, FeatureSection.Sound, "Equaliser", Glyphs.Equalizer)
    {
        Description = "Pick a preset, or shape the sound yourself";
        _write = Debounce(TimeSpan.FromMilliseconds(300), WriteBands);

        if (context.IsGen2)
        {
            byte? capability = context.FirstSupported(ControlTable.Table1, 0x53, 0x57, 0x50, 0x52);
            _subFunction = capability switch { 0x53 => 0x03, 0x57 => 0x04, 0x52 => 0x02, _ => 0x00 };
            CanAdjustBands = capability != 0x52;
            HasBassMode = capability == 0x53;
        }
        else
        {
            bool fixedOnly = context.Capabilities.Has(ControlTable.Table1, 0x53) && !context.Capabilities.Has(ControlTable.Table1, 0x51);
            _subFunction = fixedOnly ? (byte)0x03 : (byte)0x01;
            CanAdjustBands = !fixedOnly;
        }

        foreach (var code in EqualizerValues.DefaultPresets) Presets.Add(new ValueOption(code, EqualizerValues.PresetName(code)));
    }

    private SettingAddress Address => EqualizerCodec.Address(_subFunction);

    public ObservableCollection<ValueOption> Presets { get; } = new();
    public ObservableCollection<EqBandViewModel> Bands { get; } = new();
    public IReadOnlyList<ValueOption> BassModes => EqualizerValues.HighPowerBassModes;

    public bool CanAdjustBands { get; }
    public bool HasBassMode { get; }

    [ObservableProperty] private ValueOption? _selectedPreset;
    [ObservableProperty] private ValueOption? _selectedBassMode;
    [ObservableProperty] private bool _hasBands;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        if (Context.IsGen2)
        {
            yield return new(Address.Table, Address.Build(Operation.CapabilityQuery));
            yield return new(Address.Table, Address.Build(Operation.StatusQuery));
        }
        yield return new(Address.Table, Address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (Address.IsCapability(message))
        {
            ApplyCapability(EqualizerCodec.DecodeCapability(message));
            return;
        }
        if (Address.IsStatus(message) && message.HasBytes(3))
        {
            ApplyAvailability(message[2], message.ByteAt(3) is { } reason ? EqualizerValues.PresetUnavailableReason(reason) : null);
            return;
        }
        if (!Address.IsParameter(message) || EqualizerCodec.Decode(message, Context.Generation) is not { } state) return;
        if (_write.IsPending) return; // the user is moving a slider; the device reports again after the write

        var previous = SelectedPreset;
        SelectedPreset = PresetOption(state.Preset);
        if (state.BassMode is { } mode) SelectedBassMode = BassModes.Find(mode);
        if (CanAdjustBands && state.Bands.Count > 0) ApplyBands(state.Bands);
        IsAvailable = true;

        if (Address.IsNotification(message) && previous is not null && previous.Code != state.Preset)
            RaiseModeChanged(Glyphs.Equalizer, $"Equaliser · {SelectedPreset.Label}");
    }

    private void ApplyCapability(EqualizerCapability capability)
    {
        _reportedSteps = capability.Steps;
        if (capability.Presets is not { Count: > 0 } presets) return;
        var keep = SelectedPreset?.Code;
        Presets.Clear();
        foreach (var (code, name) in presets) Presets.Add(new ValueOption(code, name ?? EqualizerValues.PresetName(code)));
        _devicePresetList = true;
        SelectedPreset = keep is { } k ? PresetOption(k) : null;
    }

    private ValueOption PresetOption(byte code)
    {
        if (Presets.Find(code) is { } existing) return existing;
        var option = new ValueOption(code, EqualizerValues.PresetName(code));
        if (!_devicePresetList || code != EqualizerValues.PresetUnspecified) Presets.Add(option);
        return option;
    }

    private void ApplyBands(IReadOnlyList<int> raw)
    {
        if (Bands.Count != raw.Count)
        {
            string[] labels;
            if (EqualizerValues.KnownBandLayout(raw.Count) is { } layout)
            {
                (labels, _rawCentre, _rawMax) = layout;
            }
            else
            {
                int steps = _reportedSteps ?? 21;
                (_rawCentre, _rawMax) = ((steps - 1) / 2, steps - 1);
                labels = Enumerable.Range(1, raw.Count).Select(i => $"Band {i}").ToArray();
            }
            Bands.Clear();
            foreach (var label in labels)
                Bands.Add(new EqBandViewModel(label, -_rawCentre, _rawMax - _rawCentre, OnBandChanged));
        }
        for (int i = 0; i < Bands.Count; i++) Bands[i].SetSilently(raw[i] - _rawCentre);
        HasBands = Bands.Count > 0;
    }

    partial void OnSelectedPresetChanged(ValueOption? value)
    {
        if (IsApplyingDeviceState || value is null) return;
        _write.Flush(); // bands moved just before belong to the preset they were moved in
        _ = SelectPresetAsync(value.Code);
    }

    private async Task SelectPresetAsync(byte code)
    {
        if (await SendAsync(Address.Table, EqualizerCodec.SelectPreset(_subFunction, code, BassModeForWrite)))
            await SendAsync(Address.Table, Address.Build(Operation.ParameterQuery)); // read the preset's curve
    }

    partial void OnSelectedBassModeChanged(ValueOption? value)
    {
        if (IsApplyingDeviceState || value is null || SelectedPreset is null) return;
        Send(Address.Table, EqualizerCodec.SelectPreset(_subFunction, SelectedPreset.Code, value.Code));
    }

    private byte? BassModeForWrite => HasBassMode ? SelectedBassMode?.Code ?? 0x00 : null;

    private void OnBandChanged()
    {
        if (IsApplyingDeviceState) return;
        // Band edits are only stored in the user's own curves, as in the official app.
        if (SelectedPreset is not { } preset || !EqualizerValues.IsUserPreset(preset.Code))
            ApplySilently(() => SelectedPreset = PresetOption(EqualizerValues.PresetCustom));
        _editedPreset = SelectedPreset?.Code ?? EqualizerValues.PresetCustom;
        _write.Trigger();
    }

    private void WriteBands()
    {
        if (Bands.Count == 0) return;
        var raw = Bands.Select(b => b.Value + _rawCentre).ToArray();
        Send(Address.Table, EqualizerCodec.SetBands(_subFunction, _editedPreset, BassModeForWrite, raw));
    }

    [RelayCommand]
    private void ResetToFlat()
    {
        foreach (var band in Bands) band.SetSilently(0);
        OnBandChanged();
        _write.Flush();
    }
}
