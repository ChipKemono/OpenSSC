using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.ViewModels;

/// <summary>The Fast Pair pop-up: "New WH-1000XM5 found · Connect / Dismiss".</summary>
public sealed partial class NearbyDeviceViewModel : ObservableObject
{
    /// <summary>How long the pop-up stays when nobody answers, and once there is something new to read.</summary>
    private static readonly TimeSpan AfterFailure = TimeSpan.FromSeconds(20), AfterSuccess = TimeSpan.FromSeconds(6);

    private readonly NearbyDevice _device;
    private readonly INearbyDevices _nearby;
    private readonly Action<NearbyDevice> _paired;
    private readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new SynchronizationContext();
    private TaskCompletionSource<bool>? _pinAnswer;
    private bool _isDismissed;

    public NearbyDeviceViewModel(NearbyDevice device, INearbyDevices nearby, Action<NearbyDevice> paired)
    {
        _device = device;
        _nearby = nearby;
        _paired = paired;
        _title = $"New {device.Model?.DisplayName ?? device.Name} found";
    }

    public string Name => _device.Name;
    public string Glyph => Glyphs.ForCategory(_device.Model?.Category);

    [ObservableProperty] private string _title;
    [ObservableProperty] private string _subtitle = "Nearby and ready to pair";
    [ObservableProperty] private string _connectText = "Connect";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsWorking))] private bool _isBusy;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle))] private bool _isDone;

    /// <summary>True while the user has to compare the number on the device with the one shown here.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsWorking))] private bool _isAskingAboutPin;

    public bool IsIdle => !IsBusy && !IsDone;
    public bool IsWorking => IsBusy && !IsAskingAboutPin;

    /// <summary>The view closes the pop-up this long after the event is raised.</summary>
    public event Action<TimeSpan>? DismissRequested;

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Subtitle = "Pairing…";
        PairingResult result;
        try
        {
            result = await _nearby.PairAsync(_device.Id, ConfirmPinAsync);
        }
        catch (Exception ex)
        {
            Log.Error("Pairing failed", ex);
            result = new PairingResult(false, "Couldn't pair. Make sure the device is still in pairing mode, or pair it in Bluetooth settings.");
        }
        IsAskingAboutPin = false;
        IsBusy = false;

        if (result.IsPaired)
        {
            _paired(_device);
            Title = $"{_device.Name} is ready";
            Subtitle = "Paired. Windows connects it in a moment, and it appears in OpenSSC.";
            IsDone = true;
            DismissRequested?.Invoke(AfterSuccess);
        }
        else
        {
            Subtitle = result.Problem ?? "Couldn't pair. Make sure the device is still in pairing mode.";
            ConnectText = "Try again";
            DismissRequested?.Invoke(AfterFailure);
        }
    }

    /// <summary>Called on a Bluetooth thread while pairing.</summary>
    private Task<bool> ConfirmPinAsync(string pin)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(_ =>
        {
            // Nobody would see the question any more, and the pairing would wait for an answer.
            if (_isDismissed)
            {
                answer.TrySetResult(false);
                return;
            }
            _pinAnswer = answer;
            Subtitle = $"Does {_device.Name} show or say {pin}?";
            IsAskingAboutPin = true;
        }, null);
        return answer.Task;
    }

    [RelayCommand]
    private void AnswerPin(bool same)
    {
        IsAskingAboutPin = false;
        Subtitle = "Pairing…";
        _pinAnswer?.TrySetResult(same);
    }

    [RelayCommand]
    private void Dismiss()
    {
        _isDismissed = true;
        _pinAnswer?.TrySetResult(false);
        DismissRequested?.Invoke(TimeSpan.Zero);
    }
}
