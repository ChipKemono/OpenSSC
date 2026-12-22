using OpenSSC.Core.Diagnostics;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace OpenSSC.Bluetooth.Discovery;

public enum BluetoothAvailability
{
    /// <summary>Not read yet, or Windows didn't say.</summary>
    Unknown,
    NoAdapter,
    Off,
    On,
}

/// <summary>
/// Watches this PC's default Bluetooth adapter: whether there is one, and whether its radio is on.
/// An adapter can come and go while OpenSSC runs, and may not be ready yet when it starts with Windows.
/// </summary>
public sealed class BluetoothAdapterMonitor : IDisposable
{
    private readonly SemaphoreSlim _reading = new(1, 1);
    private DeviceWatcher? _watcher;
    private Radio? _radio;
    private volatile bool _disposed;

    public BluetoothAvailability Availability { get; private set; }

    /// <summary>This PC's address as "XX:XX:XX:XX:XX:XX", used to label it in a device's host list.</summary>
    public string? AdapterAddress { get; private set; }

    /// <summary>Raised on a background thread when <see cref="Availability"/> changes.</summary>
    public event Action? Changed;

    /// <summary>Reads the current state, then keeps watching.</summary>
    public async Task StartAsync()
    {
        await ReadAsync();
        try
        {
            _watcher = DeviceInformation.CreateWatcher(BluetoothAdapter.GetDeviceSelector());
            _watcher.Added += (_, _) => ReadAgain();
            _watcher.Removed += (_, _) => ReadAgain();
            _watcher.Updated += (_, _) => { }; // Windows reports additions and removals only when all three are handled
            _watcher.Start();
        }
        catch (Exception ex)
        {
            Log.Error("Could not watch for Bluetooth adapters", ex);
        }
    }

    private void ReadAgain() => ReadAsync().LogFailure("Reading the Bluetooth adapter");

    private async Task ReadAsync()
    {
        await _reading.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            var radio = adapter is null ? null : await adapter.GetRadioAsync();
            if (_radio is not null) _radio.StateChanged -= OnRadioStateChanged;
            _radio = radio;
            // Before reading the state, so a change in between isn't missed.
            if (_radio is not null) _radio.StateChanged += OnRadioStateChanged;
            AdapterAddress = adapter is null ? null : BluetoothAddressFormat.ToText(adapter.BluetoothAddress);
            Set(adapter is null ? BluetoothAvailability.NoAdapter : ReadRadio(radio));
        }
        catch (Exception ex)
        {
            Log.Error("Could not read the Bluetooth adapter", ex);
        }
        finally
        {
            _reading.Release();
        }
    }

    private static BluetoothAvailability ReadRadio(Radio? radio) => radio?.State switch
    {
        RadioState.On => BluetoothAvailability.On,
        RadioState.Off or RadioState.Disabled => BluetoothAvailability.Off,
        _ => BluetoothAvailability.Unknown,
    };

    private void OnRadioStateChanged(Radio sender, object args) => Set(ReadRadio(sender));

    private void Set(BluetoothAvailability availability)
    {
        if (Availability == availability) return;
        Availability = availability;
        Log.Info($"Bluetooth: {availability}{(AdapterAddress is null ? "" : $", adapter {AdapterAddress}")}");
        if (!_disposed) Changed?.Invoke();
    }

    public void Dispose()
    {
        _disposed = true;
        if (_radio is not null) _radio.StateChanged -= OnRadioStateChanged;
        try
        {
            if (_watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) _watcher.Stop();
        }
        catch { /* already stopped */ }
    }
}
