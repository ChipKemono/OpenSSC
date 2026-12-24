using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Devices;
using Windows.Devices.Bluetooth;

namespace OpenSSC.Bluetooth.Discovery;

public sealed partial class PairedSonyDevice
{
    private BluetoothDevice? _classic;
    private BluetoothLEDevice? _le;

    public bool IsClassic => _classic is not null;

    public bool IsConnected =>
        _classic?.ConnectionStatus == BluetoothConnectionStatus.Connected ||
        (_classic is null && _le?.ConnectionStatus == BluetoothConnectionStatus.Connected);

    internal void AttachClassic(BluetoothDevice device)
    {
        lock (_gate)
        {
            if (_classic is not null) return;
            _classic = device;
        }
        device.ConnectionStatusChanged += OnConnectionStatusChanged;
        lock (_gate) _wasConnected = IsConnected;
        device.NameChanged += OnNameChanged;
    }

    internal void AttachLe(BluetoothLEDevice device)
    {
        DetachLe();
        lock (_gate)
        {
            _le = device;
            LeDeviceId = device.DeviceId;
        }
        device.ConnectionStatusChanged += OnConnectionStatusChanged;
        lock (_gate)
            if (_classic is null) _wasConnected = IsConnected;
    }

    internal void DetachLe()
    {
        lock (_gate)
        {
            if (_le is null) return;
            _le.ConnectionStatusChanged -= OnConnectionStatusChanged;
            _le.Dispose();
            _le = null;
            LeDeviceId = null;
        }
    }

    private partial Task<OpenedTransport> OpenRfcommAsync(CancellationToken ct) =>
        _classic is { } classic ? RfcommTransport.ConnectAsync(classic, ct) : throw new ObjectDisposedException(nameof(PairedSonyDevice));

    private partial Task<OpenedTransport> OpenGattAsync(CancellationToken ct) =>
        GattTransport.ConnectAsync(_le?.BluetoothAddress ?? BluetoothAddress, ct);

    private void OnConnectionStatusChanged(object? sender, object args) => CheckConnection();

    private void OnNameChanged(BluetoothDevice sender, object args) => Rename(sender.Name);

    public void Dispose()
    {
        _listener?.Forget(BluetoothAddress);
        lock (_gate)
        {
            if (_classic is not null)
            {
                _classic.ConnectionStatusChanged -= OnConnectionStatusChanged;
                _classic.NameChanged -= OnNameChanged;
                _classic.Dispose();
                _classic = null;
            }
        }
        DetachLe();
    }
}
