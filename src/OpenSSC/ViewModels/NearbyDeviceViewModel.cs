using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.ViewModels;

/// <summary>The Fast Pair pop-up: "New WH-1000XM5 found · Connect / Dismiss".</summary>
public sealed partial class NearbyDeviceViewModel : ObservableObject
{
    private readonly NearbyDevice _device;
    private readonly Action<NearbyDevice> _paired;

    public NearbyDeviceViewModel(NearbyDevice device, Action<NearbyDevice> paired)
    {
        _device = device;
        _paired = paired;
        _title = $"New {device.Model?.DisplayName ?? device.Name} found";
    }

    public string Name => _device.Name;
    public string Glyph => Glyphs.ForCategory(_device.Model?.Category);

    [ObservableProperty] private string _title;
    [ObservableProperty] private string _subtitle = "Nearby and ready to pair";
    [ObservableProperty] private string _connectText = "Connect";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle))] private bool _isBusy;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle))] private bool _isDone;

    public bool IsIdle => !IsBusy && !IsDone;

    /// <summary>The view closes the pop-up when this is raised.</summary>
    public event Action<TimeSpan>? DismissRequested;

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Subtitle = "Pairing…";
        bool ok;
        try
        {
            ok = await BluetoothPairing.PairAsync(_device.Id);
        }
        catch (Exception ex)
        {
            Log.Error("Pairing failed", ex);
            ok = false;
        }
        IsBusy = false;

        if (ok)
        {
            _paired(_device);
            Title = $"{_device.Name} is ready";
            Subtitle = "Paired. Windows connects it in a moment, and it appears in OpenSSC.";
            IsDone = true;
            DismissRequested?.Invoke(TimeSpan.FromSeconds(6));
        }
        else
        {
            Subtitle = "Couldn't pair. Make sure the device is still in pairing mode.";
            ConnectText = "Try again";
        }
    }

    [RelayCommand]
    private void Dismiss() => DismissRequested?.Invoke(TimeSpan.Zero);
}
