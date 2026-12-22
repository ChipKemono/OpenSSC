using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.NoiseControl;

/// <summary>
/// Noise-cancelling optimiser: measures fit and air pressure and tunes noise cancelling
/// (calibration group, spec §5.3 and §6.4). Started and cancelled with a status set; progress
/// arrives as status notifications. Field offsets are inferred, so the card is experimental.
/// </summary>
public sealed partial class NcOptimizerViewModel : FeatureViewModel
{
    private const byte StartCalibration = 0x01, CancelCalibration = 0x00;
    private readonly SettingAddress _address;

    public NcOptimizerViewModel(FeatureContext context)
        : base(context, FeatureSection.NoiseControl, "Noise cancelling optimiser", Glyphs.Diagnostic)
    {
        Description = "Tunes noise cancelling to your head, glasses, hair and the air pressure";
        IsExperimental = true;
        byte sub = context.IsGen2
            ? context.FirstSupported(ControlTable.Table1, 0x80, 0x81, 0x82) is { } cap ? (byte)(cap - 0x80) : (byte)0x00
            : (byte)0x01;
        _address = new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.Calibration, sub);
    }

    public static bool AppliesTo(FeatureContext c) =>
        c.IsGen2 ? c.Capabilities.HasAny(ControlTable.Table1, 0x80, 0x81, 0x82) : c.Capabilities.Has(ControlTable.Table1, 0x81);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(CancelCommand))]
    private byte _progress;

    [ObservableProperty] private string _progressText = NoiseControlValues.CalibrationProgress(0x00);
    [ObservableProperty] private string? _resultText;

    public bool IsRunning => Progress is 0x01 or 0x02 or 0x10;
    public bool IsIdle => !IsRunning;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(_address.Table, _address.Build(Operation.StatusQuery));
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage m)
    {
        if (_address.IsStatus(m) && m.HasBytes(3))
        {
            Progress = m[2];
            ProgressText = NoiseControlValues.CalibrationProgress(m[2]);
            IsAvailable = true;
        }
        else if (_address.IsParameter(m) && m.HasBytes(3))
        {
            // Pressure is the last result byte for the fit-and-pressure and pressure-only variants.
            string? pressure = _address.SubFunction != 0x01 ? NoiseControlValues.PressureText(m[^1]) : null;
            ResultText = pressure is null ? null : $"Air pressure {pressure}";
            IsAvailable = true;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Start() => Send(_address.Table, _address.Build(Operation.StatusSet, StartCalibration));

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel() => Send(_address.Table, _address.Build(Operation.StatusSet, CancelCalibration));
}
