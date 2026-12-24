using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Transport;
using Tmds.DBus.Protocol;

namespace OpenSSC.Bluetooth.Transports;

public sealed partial class GattTransport
{
    /// <summary>What a write or notification takes of an ATT packet besides the data.</summary>
    private const int AttHeader = 3;

    private readonly BlueZBus _bus;
    private readonly string _device, _hostToDevice, _deviceToHost;
    private readonly int _chunk;

    private GattTransport(BlueZBus bus, string device, string hostToDevice, string deviceToHost, int chunk)
    {
        (_bus, _device, _hostToDevice, _deviceToHost, _chunk) = (bus, device, hostToDevice, deviceToHost, chunk);
        _bus.Changed += OnChanged;
    }

    /// <param name="path">The device's BlueZ object.</param>
    internal static async Task<OpenedTransport> ConnectAsync(BlueZBus bus, string path, CancellationToken ct)
    {
        string name = bus.Device(path)?.Name ?? throw new ControlServiceNotFoundException("The device isn't known over Bluetooth LE.");

        // G1: find a Sony control service. BlueZ publishes GATT services once it has read them.
        var found = FindService(bus, path);
        if (found is null)
        {
            await ReadServicesAsync(bus, path, ct).ConfigureAwait(false);
            found = FindService(bus, path);
        }
        if (found is not var (service, family)) throw new ControlServiceNotFoundException($"{name} doesn't offer a Sony settings service over Bluetooth LE.");

        var characteristics = bus.Find(BlueZBus.GattCharacteristicInterface).Where(c => c.Values.Text("Service") == service).ToList();
        string? Find(Guid id) => characteristics.Find(c => Guid.TryParse(c.Values.Text("UUID"), out var uuid) && uuid == id).Path;
        string hostToDevice = Find(family.HostToDevice) ?? throw new ControlServiceNotFoundException(IncompleteService);
        string deviceToHost = Find(family.DeviceToHost) ?? throw new ControlServiceNotFoundException(IncompleteService);

        // G2: BlueZ negotiates the ATT MTU itself; the optimal value is read for the log only.
        int mtu = characteristics.Find(c => c.Path == hostToDevice).Values.TryGetValue("MTU", out var value) && value.Type == VariantValueType.UInt16 ? value.GetUInt16() : 0;
        if (Find(ControlServiceIds.GattOptimalMtu) is { } optimal)
            Log.Info($"[{name}] GATT optimal MTU {Convert.ToHexString(await ReadValueAsync(bus, optimal, ct).ConfigureAwait(false) ?? [])}, negotiated {mtu}");

        // G3 → G4: wait for the device to report the MTU as determined.
        if (Find(ControlServiceIds.GattMtuDetermination) is { } determination)
            await WaitForMtuDeterminationAsync(bus, determination, ct).ConfigureAwait(false);

        // G5: how much the device accepts per write.
        int chunk = Math.Max(DefaultChunk, mtu - AttHeader);
        if (Find(ControlServiceIds.GattWritableLength) is { } writable && await ReadValueAsync(bus, writable, ct).ConfigureAwait(false) is { Length: > 0 } length)
            chunk = PlausibleLength(length) ?? chunk;

        // G6: notifications on the device-to-host characteristic make the session ready.
        var transport = new GattTransport(bus, path, hostToDevice, deviceToHost, chunk);
        try
        {
            await bus.CallAsync(deviceToHost, BlueZBus.GattCharacteristicInterface, "StartNotify", ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await transport.DisposeAsync().ConfigureAwait(false);
            if (ex is DBusErrorReplyException) throw new ControlChannelException("The device didn't accept the settings connection over Bluetooth LE.", ex);
            throw;
        }
        Log.Info($"[{name}] GATT {family.Name} service open, {chunk}-byte writes");
        return new OpenedTransport(transport, TransportKind.Gatt, family.Generation, "Bluetooth LE (GATT)");
    }

    private static (string Path, ControlServiceIds.GattFamily Family)? FindService(BlueZBus bus, string device)
    {
        var services = bus.Find(BlueZBus.GattServiceInterface).Where(s => s.Values.Text("Device") == device).ToList();
        foreach (var family in ControlServiceIds.GattFamilies)
        {
            var match = services.Find(s => Guid.TryParse(s.Values.Text("UUID"), out var uuid) && uuid == family.Service);
            if (match.Path is not null) return (match.Path, family);
        }
        return null;
    }

    /// <summary>Connects the Bluetooth LE side if needed, and waits until BlueZ has read its services.</summary>
    private static async Task ReadServicesAsync(BlueZBus bus, string path, CancellationToken ct)
    {
        // A Classic device is connected already. If it had these services, BlueZ would know by now.
        if (bus.Device(path) is not { } device || device.IsClassic) return;
        try
        {
            if (!device.IsConnected) await bus.CallAsync(path, BlueZBus.DeviceInterface, "Connect", ct).ConfigureAwait(false);
        }
        catch (DBusErrorReplyException ex)
        {
            throw new ControlChannelException($"{device.Name} couldn't be reached over Bluetooth LE.", ex);
        }
        await bus.WaitUntilAsync(() => bus.Device(path) is not { ServicesResolved: false }, ct).ConfigureAwait(false);
    }

    private static async Task WaitForMtuDeterminationAsync(BlueZBus bus, string characteristic, CancellationToken ct)
    {
        var determined = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(BlueZChange change)
        {
            if (NewValue(change, characteristic) is [var first, ..]) determined.TrySetResult(first);
        }

        bus.Changed += OnChanged;
        try
        {
            await bus.CallAsync(characteristic, BlueZBus.GattCharacteristicInterface, "StartNotify", ct).ConfigureAwait(false);
            var finished = await Task.WhenAny(determined.Task, Task.Delay(TimeSpan.FromSeconds(3), ct)).ConfigureAwait(false);
            if (finished == determined.Task && determined.Task.Result == 0x00)
                throw new ControlChannelException("The device reported a problem with the settings connection over Bluetooth LE.");
        }
        catch (DBusErrorReplyException ex)
        {
            Log.Info($"The device doesn't report its MTU: {ex.Message}");
        }
        finally
        {
            bus.Changed -= OnChanged;
            await StopNotifyAsync(bus, characteristic).ConfigureAwait(false);
        }
    }

    private static async Task StopNotifyAsync(BlueZBus bus, string characteristic)
    {
        try { await bus.CallAsync(characteristic, BlueZBus.GattCharacteristicInterface, "StopNotify").WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
        catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException) { /* the link may already be gone */ }
    }

    private static async Task<byte[]?> ReadValueAsync(BlueZBus bus, string characteristic, CancellationToken ct)
    {
        try
        {
            return await bus.CallAsync(characteristic, BlueZBus.GattCharacteristicInterface, "ReadValue", "a{sv}",
                static (ref MessageWriter w) => w.WriteDictionary(new Dictionary<string, VariantValue>()),
                static (message, _) => message.GetBodyReader().ReadArrayOfByte(), ct).ConfigureAwait(false);
        }
        catch (DBusErrorReplyException)
        {
            return null;
        }
    }

    /// <summary>BlueZ reports a notification as a change of the characteristic's value.</summary>
    private static byte[]? NewValue(BlueZChange change, string characteristic) =>
        change.Kind == BlueZChangeKind.Updated && change.Path == characteristic && change.Values.TryGetValue("Value", out var value) ? value.Bytes() : null;

    private void OnChanged(BlueZChange change)
    {
        if (NewValue(change, _deviceToHost) is { Length: > 0 } data) _incoming.Writer.TryWrite(data);
        else if (change.Kind == BlueZChangeKind.Reset || (change.Path == _device && change.Interface == BlueZBus.DeviceInterface &&
                 (change.Kind == BlueZChangeKind.Removed || (change.Values.ContainsKey("Connected") && !change.Values.Flag("Connected")))))
            _incoming.Writer.TryComplete();
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        for (int offset = 0; offset < data.Length; offset += _chunk)
        {
            var part = data.Slice(offset, Math.Min(_chunk, data.Length - offset)).ToArray();
            await _bus.CallAsync(_hostToDevice, BlueZBus.GattCharacteristicInterface, "WriteValue", "aya{sv}", (ref MessageWriter w) =>
            {
                w.WriteArray(part);
                w.WriteDictionary(new Dictionary<string, VariantValue> { ["type"] = "command" }); // without response
            }, cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _bus.Changed -= OnChanged;
        _incoming.Writer.TryComplete();
        // G7: closing the session means turning notifications off.
        await StopNotifyAsync(_bus, _deviceToHost).ConfigureAwait(false);
    }
}
