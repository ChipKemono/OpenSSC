using System.Runtime.InteropServices.WindowsRuntime;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace OpenSSC.Bluetooth.Transports;

public sealed partial class GattTransport
{
    private readonly BluetoothLEDevice _device;
    private readonly GattDeviceService _service;
    private readonly GattSession _session;
    private readonly GattCharacteristic _hostToDevice;
    private readonly GattCharacteristic _deviceToHost;
    private readonly int _chunk;

    private GattTransport(BluetoothLEDevice device, GattDeviceService service, GattSession session, GattCharacteristic hostToDevice,
        GattCharacteristic deviceToHost, int chunk)
    {
        _device = device;
        _service = service;
        _session = session;
        _hostToDevice = hostToDevice;
        _deviceToHost = deviceToHost;
        _chunk = chunk;
        _deviceToHost.ValueChanged += OnValueChanged;
        _device.ConnectionStatusChanged += OnConnectionStatusChanged;
    }

    public static async Task<OpenedTransport> ConnectAsync(ulong address, CancellationToken ct)
    {
        var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address).AsTask(ct)
                     ?? throw new ControlServiceNotFoundException("The device isn't known over Bluetooth LE.");
        GattDeviceService? service = null;
        GattSession? session = null;
        GattTransport? transport = null;
        try
        {
            // G1: find a Sony control service.
            var status = GattCommunicationStatus.Success;
            ControlServiceIds.GattFamily? family = null;
            foreach (var candidate in ControlServiceIds.GattFamilies)
            {
                var result = await device.GetGattServicesForUuidAsync(candidate.Service, BluetoothCacheMode.Uncached).AsTask(ct);
                if (result.Status == GattCommunicationStatus.Success && result.Services.Count > 0)
                {
                    service = result.Services[0];
                    family = candidate;
                    break;
                }
                if (result.Status != GattCommunicationStatus.Success) status = result.Status;
            }
            if (service is null || family is null)
            {
                throw status == GattCommunicationStatus.Success
                    ? new ControlServiceNotFoundException($"{device.Name} doesn't offer a Sony settings service over Bluetooth LE.")
                    : new ControlChannelException($"{device.Name} couldn't be reached over Bluetooth LE ({status}).");
            }

            session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId).AsTask(ct);
            session.MaintainConnection = true;

            var characteristics = (await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(ct)).Characteristics;
            GattCharacteristic? Find(Guid id) => characteristics.FirstOrDefault(c => c.Uuid == id);
            var hostToDevice = Find(family.HostToDevice) ?? throw new ControlServiceNotFoundException(IncompleteService);
            var deviceToHost = Find(family.DeviceToHost) ?? throw new ControlServiceNotFoundException(IncompleteService);

            // G2: Windows negotiates the ATT MTU itself; the optimal value is read for the log only.
            if (Find(ControlServiceIds.GattOptimalMtu) is { } optimal)
                Log.Info($"[{device.Name}] GATT optimal MTU {Convert.ToHexString(await ReadAsync(optimal, ct) ?? [])}, negotiated PDU {session.MaxPduSize}");

            // G3 → G4: wait for the device to report the MTU as determined.
            if (Find(ControlServiceIds.GattMtuDetermination) is { } determination)
                await WaitForMtuDeterminationAsync(determination, ct);

            // G5: how much the device accepts per write.
            int chunk = Math.Max(DefaultChunk, session.MaxPduSize - 3);
            if (Find(ControlServiceIds.GattWritableLength) is { } writable && await ReadAsync(writable, ct) is { Length: > 0 } value)
                chunk = PlausibleLength(value) ?? chunk;

            // G6: notifications on the device-to-host characteristic make the session ready.
            transport = new GattTransport(device, service, session, hostToDevice, deviceToHost, chunk);
            status = await deviceToHost.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(ct);
            if (status != GattCommunicationStatus.Success)
                throw new ControlChannelException($"The device didn't accept the settings connection over Bluetooth LE ({status}).");

            Log.Info($"[{device.Name}] GATT {family.Name} service open, {chunk}-byte writes");
            return new OpenedTransport(transport, TransportKind.Gatt, family.Generation, "Bluetooth LE (GATT)");
        }
        catch
        {
            // Nothing is written to the device here: notifications were never turned on.
            if (transport is not null) transport.Release();
            else
            {
                session?.Dispose();
                service?.Dispose();
                device.Dispose();
            }
            throw;
        }
    }

    private static async Task WaitForMtuDeterminationAsync(GattCharacteristic characteristic, CancellationToken ct)
    {
        var determined = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
        {
            var bytes = args.CharacteristicValue.ToArray();
            if (bytes.Length > 0) determined.TrySetResult(bytes[0]);
        }

        characteristic.ValueChanged += OnChanged;
        try
        {
            await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(ct);
            var finished = await Task.WhenAny(determined.Task, Task.Delay(TimeSpan.FromSeconds(3), ct));
            if (finished == determined.Task && determined.Task.Result == 0x00)
                throw new ControlChannelException("The device reported a problem with the settings connection over Bluetooth LE.");
        }
        finally
        {
            characteristic.ValueChanged -= OnChanged;
            try
            {
                await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None).AsTask(CancellationToken.None);
            }
            catch { /* best effort */ }
        }
    }

    private static async Task<byte[]?> ReadAsync(GattCharacteristic characteristic, CancellationToken ct)
    {
        var result = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct);
        return result.Status == GattCommunicationStatus.Success ? result.Value.ToArray() : null;
    }

    private void OnValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args) =>
        _incoming.Writer.TryWrite(args.CharacteristicValue.ToArray());

    private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected) _incoming.Writer.TryComplete();
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        for (int offset = 0; offset < data.Length; offset += _chunk)
        {
            var part = data.Slice(offset, Math.Min(_chunk, data.Length - offset)).ToArray();
            var status = await _hostToDevice.WriteValueAsync(part.AsBuffer(), GattWriteOption.WriteWithoutResponse)
                .AsTask(cancellationToken).ConfigureAwait(false);
            if (status != GattCommunicationStatus.Success)
                throw new IOException($"GATT write failed ({status}).");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            // G7: closing the session means turning notifications off.
            await _deviceToHost.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.None).AsTask().ConfigureAwait(false);
        }
        catch { /* the link may already be gone */ }
        Release();
    }

    private void Release()
    {
        _deviceToHost.ValueChanged -= OnValueChanged;
        _device.ConnectionStatusChanged -= OnConnectionStatusChanged;
        _incoming.Writer.TryComplete();
        _session.Dispose();
        _service.Dispose();
        _device.Dispose();
    }
}
