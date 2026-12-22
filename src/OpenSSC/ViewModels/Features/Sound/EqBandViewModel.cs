using CommunityToolkit.Mvvm.ComponentModel;

namespace OpenSSC.ViewModels.Features.Sound;

/// <summary>
/// One equaliser slider. <see cref="Value"/> is shown centred on zero; the owning feature converts
/// to and from the device's raw steps.
/// </summary>
public sealed partial class EqBandViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _silent;

    public EqBandViewModel(string label, int minimum, int maximum, Action changed)
    {
        _label = label;
        _minimum = minimum;
        _maximum = maximum;
        _changed = changed;
    }

    [ObservableProperty] private string _label;
    [ObservableProperty] private int _minimum;
    [ObservableProperty] private int _maximum;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ValueText))] private int _value;

    public string ValueText => Value > 0 ? $"+{Value}" : Value.ToString();

    /// <summary>Sets the value from device data without reporting a user change.</summary>
    public void SetSilently(int value)
    {
        _silent = true;
        try { Value = Math.Clamp(value, Minimum, Maximum); }
        finally { _silent = false; }
    }

    partial void OnValueChanged(int value)
    {
        if (!_silent) _changed();
    }
}
