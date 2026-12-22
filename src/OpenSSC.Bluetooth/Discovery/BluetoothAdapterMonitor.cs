using OpenSSC.Core.Diagnostics;
using Windows.Devices.Bluetooth;
using Windows.Devices.Radios;

namespace OpenSSC.Bluetooth.Discovery;

/// <summary>Watches this PC's default Bluetooth adapter: whether there is one, and whether its radio is on.</summary>
public sealed class BluetoothAdapterMonitor : IDisposable
{
    private Radio? _radio;

    public bool HasAdapter { get; private set; }
    public bool IsRadioOn { get; private set; }

    /// <summary>This PC's address as "XX:XX:XX:XX:XX:XX", used to label it in a device's host list.</summary>
    public string? AdapterAddress { get; private set; }

    /// <summary>Raised on a background thread when the radio is switched on or off.</summary>
    public event Action? Changed;

    public async Task StartAsync()
    {
        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            HasAdapter = adapter is not null;
            if (adapter is null)
            {
                Log.Warn("No Bluetooth adapter found");
                return;
            }
            AdapterAddress = BluetoothAddressFormat.ToText(adapter.BluetoothAddress);
            _radio = await adapter.GetRadioAsync();
            IsRadioOn = _radio?.State == RadioState.On;
            if (_radio is not null) _radio.StateChanged += OnRadioStateChanged;
            Log.Info($"Bluetooth adapter {AdapterAddress}, radio {(IsRadioOn ? "on" : "off")}");
        }
        catch (Exception ex)
        {
            Log.Error("Could not read the Bluetooth adapter", ex);
        }
    }

    private void OnRadioStateChanged(Radio sender, object args)
    {
        IsRadioOn = sender.State == RadioState.On;
        Log.Info($"Bluetooth radio {(IsRadioOn ? "on" : "off")}");
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_radio is not null) _radio.StateChanged -= OnRadioStateChanged;
    }
}
