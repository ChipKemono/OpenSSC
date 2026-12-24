using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Bluetooth.Discovery;

/// <summary>
/// Watches this PC's Bluetooth adapter: whether there is one, and whether its radio is on. With
/// several adapters it is about the first one that is on. Without the BlueZ service there is none.
/// </summary>
public sealed class BluetoothAdapterMonitor : IDisposable
{
    private readonly BlueZBus _bus;
    private readonly Lock _gate = new();
    private bool _disposed;

    public BluetoothAdapterMonitor() : this(BlueZBus.Shared) { }

    internal BluetoothAdapterMonitor(BlueZBus bus) => _bus = bus;

    public BluetoothAvailability Availability { get; private set; }

    /// <summary>This PC's address as "XX:XX:XX:XX:XX:XX", used to label it in a device's host list.</summary>
    public string? AdapterAddress { get; private set; }

    /// <summary>Raised on a background thread when <see cref="Availability"/> changes.</summary>
    public event Action? Changed;

    /// <summary>Reads the current state, then keeps watching.</summary>
    public async Task StartAsync()
    {
        try
        {
            _bus.Changed += OnBusChanged;
            await _bus.StartAsync();
            Read();
        }
        catch (Exception ex)
        {
            Log.Error("Could not connect to the Bluetooth service", ex);
        }
    }

    private void OnBusChanged(BlueZChange change)
    {
        if (change.Kind == BlueZChangeKind.Reset || change.Interface == BlueZBus.AdapterInterface) Read();
    }

    private void Read()
    {
        lock (_gate)
        {
            if (_disposed) return;
            var adapter = _bus.Adapter;
            AdapterAddress = adapter?.Address;
            var availability = adapter switch
            {
                null => BluetoothAvailability.NoAdapter,
                { IsPowered: true } => BluetoothAvailability.On,
                _ => BluetoothAvailability.Off,
            };
            if (Availability == availability) return;
            Availability = availability;
            Log.Info($"Bluetooth: {availability}{(AdapterAddress is null ? "" : $", adapter {AdapterAddress}")}");
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _bus.Changed -= OnBusChanged;
        lock (_gate) _disposed = true;
    }
}
