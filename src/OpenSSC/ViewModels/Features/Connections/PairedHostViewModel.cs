using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Connections;

/// <summary>A phone, PC or tablet in the device's own pairing list.</summary>
public sealed partial class PairedHostViewModel : ObservableObject
{
    private readonly Func<PairedHostViewModel, HostAction, Task> _act;
    private readonly Func<PairedHostViewModel, Task>? _playHere;

    public PairedHostViewModel(string address, Func<PairedHostViewModel, HostAction, Task> act, Func<PairedHostViewModel, Task>? playHere)
    {
        Address = address;
        _act = act;
        _playHere = playHere;
    }

    /// <summary>"XX:XX:XX:XX:XX:XX", exactly as the device reports it.</summary>
    public string Address { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DisplayName))] private string _name = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Glyph))] private uint _classOfDevice;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsConnected), nameof(StatusText), nameof(CanPlayHere))] private int _slot;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText), nameof(CanPlayHere))] private bool _isPlaying;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText))] private bool _isThisPc;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle))] private bool _isBusy;

    public bool IsConnected => Slot != 0;
    public bool IsIdle => !IsBusy;
    public bool CanPlayHere => _playHere is not null && IsConnected && !IsPlaying;
    public string DisplayName => string.IsNullOrWhiteSpace(Name) || Name == "-" ? Address : Name;
    public string Glyph => IsThisPc ? Glyphs.Laptop : Glyphs.ForClassOfDevice(ClassOfDevice);

    public string StatusText
    {
        get
        {
            string state = IsPlaying ? "Connected · Playing" : IsConnected ? "Connected" : "Paired";
            return IsThisPc ? $"{state} · This PC" : state;
        }
    }

    [RelayCommand] private Task Connect() => _act(this, HostAction.Connect);
    [RelayCommand] private Task Disconnect() => _act(this, HostAction.Disconnect);
    [RelayCommand] private Task Unpair() => _act(this, HostAction.Unpair);
    [RelayCommand] private Task PlayHere() => _playHere?.Invoke(this) ?? Task.CompletedTask;
}
