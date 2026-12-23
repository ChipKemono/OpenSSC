using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Sessions;
using Windows.Devices.Bluetooth;

namespace OpenSSC.Bluetooth.Discovery;

/// <summary>
/// A Sony device paired with this PC's Bluetooth adapter. Usually a Bluetooth Classic device,
/// optionally with an LE counterpart (Windows lists some dual-mode devices twice). A device paired only
/// over LE is listed, but OpenSSC doesn't connect to it by itself: it shows as connected once Windows or
/// another app has opened the link. Opens the control channel over RFCOMM, falling back to GATT or, for Music Centre
/// devices that open the channel themselves, to the one the device opened.
/// </summary>
public sealed class PairedSonyDevice : IDeviceEndpoint, IDisposable
{
    /// <summary>
    /// How long to leave for the device to open a channel itself, when it offers no service. Devices
    /// do so shortly after connecting.
    /// </summary>
    private static readonly TimeSpan IncomingWait = TimeSpan.FromSeconds(6);

    private static readonly TimeSpan IncomingPoll = TimeSpan.FromMilliseconds(250);

    private readonly object _gate = new();
    private readonly MusicCentreListener? _listener;
    private BluetoothDevice? _classic;
    private BluetoothLEDevice? _le;
    private string _name;
    private bool _wasConnected;

    internal PairedSonyDevice(string id, string name, ulong address, ControlServiceIds.RfcommService? rfcommService,
        MusicCentreListener? listener = null)
    {
        Id = id;
        _name = name;
        BluetoothAddress = address;
        Address = BluetoothAddressFormat.ToText(address);
        RfcommService = rfcommService;
        Model = ModelCatalog.Match(name);

        // Sound Connect devices never open a channel to the PC.
        bool isSoundConnect = rfcommService?.Protocol == ControlProtocol.SoundConnect || Model?.Generation is not null;
        if (!isSoundConnect && listener is not null)
        {
            _listener = listener;
            listener.Accept(address, () => ChannelOffered?.Invoke(this, EventArgs.Empty));
        }
    }

    public string Id { get; }
    public string Name => _name;
    public ModelInfo? Model { get; private set; }
    public string? Address { get; }
    public ulong BluetoothAddress { get; }

    /// <summary>The RFCOMM control service in the cached SDP records, if one was found.</summary>
    public ControlServiceIds.RfcommService? RfcommService { get; }

    /// <summary>Windows device ID of the LE counterpart, when there is one.</summary>
    public string? LeDeviceId { get; private set; }

    public bool IsClassic => _classic is not null;

    public bool IsConnected =>
        _classic?.ConnectionStatus == BluetoothConnectionStatus.Connected ||
        (_classic is null && _le?.ConnectionStatus == BluetoothConnectionStatus.Connected);

    public event EventHandler? ConnectionChanged;
    public event EventHandler? ChannelOffered;
    public event EventHandler? NameChanged;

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

    /// <summary>
    /// Opens the control channel: one the device has opened itself, or over RFCOMM. Only when the
    /// device has no RFCOMM control service at all (or is LE-only) does it fall back to the Sony GATT
    /// service. A busy RFCOMM channel is reported as is, so retries stay quick.
    /// </summary>
    public async Task<OpenedTransport> OpenControlTransportAsync(CancellationToken cancellationToken)
    {
        if (_listener?.Take(BluetoothAddress) is { } opened) return opened;

        if (_classic is not { } classic) return await OpenGattAsync(cancellationToken);

        ControlServiceNotFoundException noRfcommService;
        try
        {
            return await RfcommTransport.ConnectAsync(classic, cancellationToken);
        }
        catch (ControlServiceNotFoundException ex)
        {
            noRfcommService = ex;
            Log.Info($"[{Name}] {ex.Message} Trying Bluetooth LE.");
        }

        using var gattCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var gatt = OpenGattAsync(gattCts.Token);
        OpenedTransport? incoming;
        try
        {
            incoming = await WaitForIncomingAsync(gatt, cancellationToken);
        }
        catch
        {
            CloseUnused(gatt); // it can still open just as the time runs out
            throw;
        }
        if (incoming is not null)
        {
            await gattCts.CancelAsync();
            CloseUnused(gatt);
            return incoming;
        }
        try
        {
            return await gatt;
        }
        catch (ControlServiceNotFoundException ex)
        {
            Log.Info($"[{Name}] {ex.Message}");
            throw noRfcommService;
        }
    }

    /// <summary>The Sony GATT service lives on the LE counterpart, or on the same address for dual-mode devices.</summary>
    private Task<OpenedTransport> OpenGattAsync(CancellationToken ct) =>
        GattTransport.ConnectAsync(_le?.BluetoothAddress ?? BluetoothAddress, ct);

    /// <summary>
    /// Waits for the device to open a channel itself: while the GATT service is being tried, and for a
    /// while after that has failed. Null when it doesn't, or when the GATT service opened first.
    /// </summary>
    private async Task<OpenedTransport?> WaitForIncomingAsync(Task<OpenedTransport> gatt, CancellationToken ct)
    {
        if (_listener is null) return null;
        for (var waited = TimeSpan.Zero; waited < IncomingWait && !gatt.IsCompletedSuccessfully;)
        {
            if (_listener.Take(BluetoothAddress) is { } opened) return opened;
            if (gatt.IsCompleted)
            {
                if (waited == TimeSpan.Zero) Log.Info($"[{Name}] waiting for the device to open a Music Centre channel");
                waited += IncomingPoll;
            }
            await Task.Delay(IncomingPoll, ct);
        }
        return null;
    }

    private static void CloseUnused(Task<OpenedTransport> attempt) => attempt.ContinueWith(
        async a => { if (a.IsCompletedSuccessfully) await a.Result.Transport.DisposeAsync(); else _ = a.Exception; },
        CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap().LogFailure("Closing an unused LE channel");

    private void OnConnectionStatusChanged(object? sender, object args)
    {
        bool connected = IsConnected;
        if (!connected) _listener?.Drop(BluetoothAddress);
        // The LE counterpart reports here too, although it doesn't decide whether the device is connected.
        lock (_gate)
        {
            if (connected == _wasConnected) return;
            _wasConnected = connected;
        }
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnNameChanged(BluetoothDevice sender, object args)
    {
        if (string.IsNullOrWhiteSpace(sender.Name) || sender.Name == _name) return;
        _name = sender.Name;
        Model = ModelCatalog.Match(_name) ?? Model;
        NameChanged?.Invoke(this, EventArgs.Empty);
    }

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
