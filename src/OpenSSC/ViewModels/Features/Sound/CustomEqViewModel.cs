using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;

namespace OpenSSC.ViewModels.Features.Sound;

/// <summary>
/// Custom equaliser with bands described by the device (generation 2, EQ sub-function 0x31,
/// capability 0x55). Confirmed on a ULT FIELD 7: 7 bands, 21 steps, usable only while the Custom
/// sound effect is selected.
/// </summary>
public sealed partial class CustomEqViewModel : FeatureViewModel
{
    private readonly Debouncer _write;
    private string[]? _labels;
    private int _steps = 21;

    public CustomEqViewModel(FeatureContext context)
        : base(context, FeatureSection.Sound, "Custom equaliser", Glyphs.Slider)
    {
        Description = "Shape the sound band by band";
        _write = Debounce(TimeSpan.FromMilliseconds(300), WriteBands);
    }

    public ObservableCollection<EqBandViewModel> Bands { get; } = new();

    private int Centre => (_steps - 1) / 2;
    private int MaxStep => _steps - 1;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        var a = CustomEqCodec.Address;
        yield return new(a.Table, a.Build(Operation.CapabilityQuery));
        yield return new(a.Table, a.Build(Operation.ExtendedQuery));
        yield return new(a.Table, a.Build(Operation.StatusQuery));
        yield return new(a.Table, a.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        var a = CustomEqCodec.Address;
        if (CustomEqCodec.DecodeCapability(message) is { } shape)
        {
            _steps = shape.Steps;
            EnsureBands(shape.Bands);
        }
        else if (CustomEqCodec.DecodeBandLabels(message) is { } labels)
        {
            _labels = labels;
            EnsureBands(labels.Length);
            for (int i = 0; i < Bands.Count && i < labels.Length; i++) Bands[i].Label = labels[i];
        }
        else if (a.IsStatus(message) && message.HasBytes(3))
        {
            ApplyAvailability(message[2], $"Set {SoundEffectViewModel.TitleFor(Context)} to Custom to adjust these bands");
        }
        else if (CustomEqCodec.DecodeBands(message) is { Length: > 0 } steps)
        {
            EnsureBands(steps.Length);
            IsAvailable = true;
            if (_write.IsPending && Bands.Count == steps.Length) return; // the user is moving a slider
            for (int i = 0; i < Bands.Count; i++) Bands[i].SetSilently(steps[i] - Centre);
        }
    }

    private void EnsureBands(int count)
    {
        if (count is <= 0 or > 16) return;
        if (Bands.Count == count)
        {
            foreach (var band in Bands)
            {
                band.Minimum = -Centre;
                band.Maximum = MaxStep - Centre;
            }
            return;
        }
        Bands.Clear();
        for (int i = 0; i < count; i++)
        {
            string label = _labels is { } l && i < l.Length ? l[i] : $"Band {i + 1}";
            Bands.Add(new EqBandViewModel(label, -Centre, MaxStep - Centre, _write.Trigger));
        }
    }

    private void WriteBands()
    {
        if (Bands.Count == 0) return;
        Send(ControlTable.Table1, CustomEqCodec.SetBands(Bands.Select(b => b.Value + Centre).ToArray()));
    }

    [RelayCommand]
    private void ResetToFlat()
    {
        foreach (var band in Bands) band.SetSilently(0);
        WriteBands();
    }
}
