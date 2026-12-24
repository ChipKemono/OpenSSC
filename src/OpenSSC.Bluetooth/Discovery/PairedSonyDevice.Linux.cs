using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;

namespace OpenSSC.Bluetooth.Discovery;

public sealed partial class PairedSonyDevice
{
    private BlueZBus _bus = null!;
    private volatile BlueZDevice _device = null!;

    internal static PairedSonyDevice Create(BlueZBus bus, BlueZDevice device, BlueZDevice? twin, MusicCentreListener listener)
    {
        string name = device.Name ?? BluetoothAddressFormat.ToText(device.Address);
        return new PairedSonyDevice(device.Path, device.IsClassic ? name : ModelCatalog.StripLePrefix(name), device.Address,
            RfcommTransport.FindService(device), device.IsClassic ? listener : null)
        {
            _bus = bus,
            _device = device,
            LeDeviceId = twin?.Path ?? (device.IsClassic ? null : device.Path),
            _wasConnected = device.IsConnected,
        };
    }

    public bool IsClassic => _device.IsClassic;

    public bool IsConnected => _device.IsConnected;

    /// <summary>Takes over what BlueZ says about the device now.</summary>
    internal void Update(BlueZDevice device, BlueZDevice? twin)
    {
        _device = device;
        LeDeviceId = twin?.Path ?? (device.IsClassic ? null : device.Path);
        Rename(device.IsClassic || device.Name is null ? device.Name : ModelCatalog.StripLePrefix(device.Name));
        CheckConnection();
    }

    private partial Task<OpenedTransport> OpenRfcommAsync(CancellationToken ct) => RfcommTransport.ConnectAsync(_bus, Id, ct);

    private partial Task<OpenedTransport> OpenGattAsync(CancellationToken ct) => GattTransport.ConnectAsync(_bus, LeDeviceId ?? Id, ct);

    public void Dispose() => _listener?.Forget(BluetoothAddress);
}
