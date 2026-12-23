using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.NoiseControl;

/// <summary>
/// Noise-cancelling optimiser: measures fit and air pressure and tunes noise cancelling
/// (calibration group, spec §5.3 and §6.4). Started and cancelled with a status set; progress
/// arrives as status notifications.
/// <para>
/// Generation 1 (WH-1000XM4 and others) puts a status byte before the command and the progress:
/// start is <c>84 01 00 01</c>, cancel <c>84 01 00 00</c>, and progress arrives as
/// <c>85 01 &lt;status&gt; &lt;step&gt;</c> (public WH-1000XM4 traffic and protocol headers).
/// The generation-2 offsets are inferred, so the card is experimental there.
/// </para>
/// </summary>
public sealed partial class NcOptimizerViewModel : FeatureViewModel
{
    private const byte StartCalibration = 0x01, CancelCalibration = 0x00;
    private readonly SettingAddress _address;
    private bool _isSending;

    public NcOptimizerViewModel(FeatureContext context)
        : base(context, FeatureSection.NoiseControl, "Noise cancelling optimiser", Glyphs.Diagnostic)
    {
        Description = "Tunes noise cancelling to your head, glasses, hair and the air pressure";
        IsExperimental = context.IsGen2;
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

    /// <summary>Generation 1 has a status byte at offset 2; the command and the progress follow it.</summary>
    private int ProgressOffset => Context.IsGen2 ? 2 : 3;
    public bool IsIdle => !IsRunning;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(_address.Table, _address.Build(Operation.StatusQuery));
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (_address.IsStatus(message) && message.ByteAt(ProgressOffset) is { } step)
        {
            Progress = step;
            ProgressText = NoiseControlValues.CalibrationProgress(step);
            IsAvailable = true;
        }
        else if (_address.IsParameter(message) && message.HasBytes(3))
        {
            // Pressure is the last result byte for the fit-and-pressure and pressure-only variants.
            // Generation 1: personal type, personal result, pressure type (0x01 = measured), pressure.
            string? pressure = Context.IsGen2
                ? _address.SubFunction != 0x01 ? NoiseControlValues.PressureText(message[^1]) : null
                : message.ByteAt(4) == 0x01 && message.ByteAt(5) is { } p ? NoiseControlValues.PressureText(p) : null;
            ResultText = pressure is null ? null : $"Air pressure {pressure}";
            IsAvailable = true;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task Start() => SendOnceAsync(StartCalibration);

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private Task Cancel() => SendOnceAsync(CancelCalibration);

    /// <summary>Ignores further presses until the device has the first one.</summary>
    private async Task SendOnceAsync(byte control)
    {
        if (_isSending) return;
        _isSending = true;
        try { await SendAsync(_address.Table, Command(control)); }
        finally { _isSending = false; }
    }

    private byte[] Command(byte control) => Context.IsGen2
        ? _address.Build(Operation.StatusSet, control)
        : _address.Build(Operation.StatusSet, 0x00, control);
}
