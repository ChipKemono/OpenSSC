using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.MusicCentre;
using OpenSSC.ViewModels.Features.Sound;

namespace OpenSSC.ViewModels.Features.MusicCentre;

/// <summary>One setting of a Music Centre device: its current state, and the editor for its kind.</summary>
public sealed partial class DeviceControlViewModel : ObservableObject, IDisposable
{
    private readonly MusicCentreSession _session;
    private readonly FeatureContext _context;
    private readonly Debouncer _numberWrite, _bandWrite;
    private bool _applying;
    private int _writes;

    public DeviceControlViewModel(DeviceControl control, MusicCentreSession session, FeatureContext context)
    {
        _control = control;
        _session = session;
        _context = context;
        _numberWrite = new Debouncer(TimeSpan.FromMilliseconds(200), () => Write(new ControlWrite { Value = Number }), context.Time);
        _bandWrite = new Debouncer(TimeSpan.FromMilliseconds(300), () => Write(new ControlWrite { Bands = Bands.ToDictionary(b => b.Id, b => b.Slider.Value) }), context.Time);
        foreach (var band in control.Bands)
            Bands.Add(new Band(band.Id, new EqBandViewModel(band.Label, (int)control.Minimum, (int)control.Maximum, OnBandChanged)));
        BandSliders = Bands.Select(b => b.Slider).ToArray();
    }

    public string Key => Control.Key;
    public string Title => Control.Title;

    public bool IsToggle => Control.Kind == ControlKind.Toggle;
    public bool HasChoices => Control.Kind is ControlKind.Choice or ControlKind.Equaliser && Control.Options.Count > 0;
    public bool IsNumber => Control.Kind == ControlKind.Number;
    public bool IsStepper => Control.Kind == ControlKind.Stepper;
    public bool IsEqualiser => Control.Kind == ControlKind.Equaliser;
    public bool IsAction => Control.Kind == ControlKind.Action;
    public bool IsText => Control.Kind == ControlKind.Text;
    public bool IsLabel => Control.Kind == ControlKind.Label;

    /// <summary>The control as last described. A device can change a range or a list of choices while connected.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Title), nameof(HasChoices), nameof(NumberText))] private DeviceControl _control;

    /// <summary>False until the device has reported this setting.</summary>
    [ObservableProperty] private bool _isAvailable;

    [ObservableProperty] private bool _isEnabled = true;
    [ObservableProperty] private bool _isOn;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NumberText))] private double _number;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NumberText))] private bool _hasNumber;
    [ObservableProperty] private string? _text;
    [ObservableProperty] private ControlOption? _selected;

    /// <summary>The choices the device allows right now.</summary>
    public ObservableCollection<ControlOption> Options { get; } = new();

    private List<Band> Bands { get; } = [];
    public IReadOnlyList<EqBandViewModel> BandSliders { get; }

    public string NumberText => !HasNumber ? "" :
        Number.ToString("F" + Control.Decimals, CultureInfo.CurrentCulture) + (Control.Unit is { } unit ? $" {unit}" : "");

    /// <summary>Shows what the device reported. Called on the UI thread.</summary>
    public void Apply(DeviceControl control, ControlState state)
    {
        // While a change is on its way, the device may still be reporting the value before it.
        // WriteAsync applies the final state when it's done.
        if (_writes > 0 || _numberWrite.IsPending || _bandWrite.IsPending) return;
        _applying = true;
        try
        {
            if (!ReferenceEquals(control, Control))
            {
                Control = control;
                foreach (var band in Bands)
                    if (control.Bands.FirstOrDefault(b => b.Id == band.Id) is { } described) band.Slider.Label = described.Label;
            }
            IsEnabled = state.IsEnabled;
            Text = state.Text;
            ApplyChoices(control, state);
            if (IsToggle) IsOn = state.Value is not (null or 0);
            if ((IsNumber || IsStepper) && state.Value is { } number)
            {
                Number = IsNumber ? Math.Clamp(number, control.Minimum, control.Maximum) : number;
                HasNumber = true;
            }
            foreach (var band in Bands)
                if (state.Bands.TryGetValue(band.Id, out int level)) band.Slider.SetSilently(level);
            IsAvailable = true;
        }
        finally
        {
            _applying = false;
        }
    }

    private void ApplyChoices(DeviceControl control, ControlState state)
    {
        if (!HasChoices) return;
        // Keep the current choice in the list even if the device wouldn't allow picking it now.
        var allowed = control.Options.Where(o => !state.DisabledOptions.Contains(o.Id) || o.Id == state.Value).ToList();
        if (!allowed.SequenceEqual(Options))
        {
            Options.Clear();
            foreach (var option in allowed) Options.Add(option);
        }
        Selected = state.Value is { } value ? Options.FirstOrDefault(o => o.Id == value) : null;
    }

    partial void OnIsOnChanged(bool value) => WriteNow(new ControlWrite { Value = value ? 1 : 0 });

    partial void OnSelectedChanged(ControlOption? value)
    {
        if (value is not null) WriteNow(new ControlWrite { Value = value.Id });
    }

    partial void OnNumberChanged(double value)
    {
        if (!_applying && IsNumber) _numberWrite.Trigger();
    }

    private void OnBandChanged() => _bandWrite.Trigger();

    [RelayCommand]
    private void Increase() => Write(new ControlWrite { Value = 1 });

    [RelayCommand]
    private void Decrease() => Write(new ControlWrite { Value = -1 });

    [RelayCommand]
    private void Run() => Write(new ControlWrite { Value = 1 });

    [RelayCommand]
    private void ApplyText() => Write(new ControlWrite { Text = Text });

    [RelayCommand]
    private void ResetToFlat()
    {
        foreach (var band in Bands) band.Slider.SetSilently(0);
        _bandWrite.Trigger();
        _bandWrite.Flush();
    }

    private void WriteNow(ControlWrite write)
    {
        if (!_applying) Write(write);
    }

    private void Write(ControlWrite write) => _ = WriteAsync(write);

    private async Task WriteAsync(ControlWrite write)
    {
        _writes++;
        try
        {
            if (Control.NeedsConfirmation && !await _context.Dialogs.ConfirmAsync($"{Title}?",
                    IsAction
                        ? $"{_context.DeviceName} carries this out straight away. It may disconnect."
                        : $"{_context.DeviceName} asks you to confirm this change.",
                    IsAction ? Title : "Change"))
                return;
            if (HasChoices && write.Bands is null && Control.MayDisconnect(_session.StateOf(Key)?.Value, (int)write.Value) &&
                !await _context.Dialogs.ConfirmAsync("Switch input?",
                    $"{_context.DeviceName} may disconnect from this PC when it leaves its Bluetooth input. " +
                    "To control it from here again, switch it back to Bluetooth and reconnect it.", "Switch"))
                return;
            if (!await _session.WriteAsync(Control, write))
                Log.Warn($"[{_context.DeviceName}] {Title}: the device didn't accept the change");
        }
        catch (Exception ex)
        {
            Log.Error($"[{_context.DeviceName}] {Title}: write failed", ex);
        }
        finally
        {
            _writes--;
            // The session has read the setting back by now: show what the device kept.
            if (_session.StateOf(Key) is { } state) Apply(Control, state);
        }
    }

    public void Dispose()
    {
        _numberWrite.Dispose();
        _bandWrite.Dispose();
    }

    private sealed record Band(int Id, EqBandViewModel Slider);
}
