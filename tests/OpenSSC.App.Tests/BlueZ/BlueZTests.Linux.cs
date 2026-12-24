using System.Collections.Concurrent;
using OpenSSC.Bluetooth;
using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Bluetooth.Discovery;
using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;
using OpenSSC.Core.Transport;
using Tmds.DBus.Protocol;

namespace OpenSSC.AppTests.BlueZ;

/// <summary>The Linux side of the Bluetooth project against a stand-in for BlueZ on a D-Bus daemon of our own.</summary>
public sealed class BlueZTests : IAsyncLifetime
{
    private const string Headphones = "AC:80:0A:12:34:56", Soundbar = "AC:80:0A:65:43:21";
    private static readonly string Gen2 = ControlServiceIds.RfcommGen2.ToString();
    private static readonly string Host = ControlServiceIds.MusicCentreHost.ToString();

    private PrivateBus _daemon = null!;
    private FakeBlueZ _bluez = null!;
    private BlueZBus _bus = null!;
    private PairedDeviceWatcher _watcher = null!;
    private readonly ConcurrentDictionary<string, PairedSonyDevice> _listed = new();

    public async ValueTask InitializeAsync()
    {
        _daemon = new PrivateBus();
        _bluez = await FakeBlueZ.StartAsync(_daemon.Address);
        _bus = new BlueZBus(_daemon.Address);
        _watcher = new PairedDeviceWatcher(_bus);
        _watcher.DeviceAdded += d => _listed[d.Id] = d;
        _watcher.DeviceRemoved += d => _listed.TryRemove(d.Id, out _);
    }

    public async ValueTask DisposeAsync()
    {
        if (_daemon is null) return; // skipped
        await _watcher.DisposeAsync();
        _bus.Dispose();
        await _bluez.DisposeAsync();
        _daemon.Dispose();
    }

    private async Task WatchAsync()
    {
        await _bus.StartAsync();
        _watcher.Start();
    }

    private static Task Until(Func<bool> condition) => TestSupport.WaitUntil(condition);

    // --- The list

    [Fact]
    public async Task Lists_paired_Sony_devices_only()
    {
        string known = _bluez.AddDevice(Headphones, "WH-1000XM5");
        string renamed = _bluez.AddDevice(Soundbar, "Living room", services: [Gen2]);
        _bluez.AddDevice("00:00:5E:00:53:10", "Joy-Con (R)");
        _bluez.AddDevice("00:00:5E:00:53:11", "WF-1000XM5", paired: false);
        await WatchAsync();

        Assert.Equal([known, renamed], _listed.Keys.Order());
        Assert.Equal("WH-1000XM5", _listed[known].Model?.Model);
        Assert.Equal(Headphones, _listed[known].Address);
    }

    [Fact]
    public async Task Follows_pairing_naming_connecting_and_unpairing()
    {
        await WatchAsync();
        string path = _bluez.AddDevice(Headphones, null, paired: false);
        _bluez.Set(path, "Paired", true);
        _bluez.Set(path, "Name", "WH-1000XM5");
        await Until(() => _listed.ContainsKey(path));

        var device = _listed[path];
        int changes = 0;
        device.ConnectionChanged += (_, _) => changes++;
        _bluez.Set(path, "Connected", true);
        await Until(() => device.IsConnected);
        _bluez.Set(path, "RSSI", (short)-50);
        _bluez.Set(path, "Name", "My headphones");
        await Until(() => device.Name == "My headphones");
        Assert.True(_listed.ContainsKey(path)); // still listed, though nothing says Sony any more
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task Unpairing_removes_it()
    {
        string path = _bluez.AddDevice(Headphones, "WH-1000XM5");
        await WatchAsync();
        _bluez.Remove(path);
        await Until(() => _listed.IsEmpty);
    }

    [Fact]
    public async Task Merges_a_separate_Bluetooth_LE_entry()
    {
        string classic = _bluez.AddDevice(Headphones, "WH-1000XM5");
        string le = _bluez.AddDevice("5B:00:00:00:00:01", "LE_WH-1000XM5", classic: false);
        await WatchAsync();

        Assert.Equal(classic, Assert.Single(_listed).Key);
        Assert.Equal(le, _listed[classic].LeDeviceId);

        _bluez.Remove(classic);
        await Until(() => _listed.Keys.SequenceEqual([le]));
        Assert.Equal("WH-1000XM5", _listed[le].Name);
    }

    [Fact]
    public async Task A_Bluetooth_LE_link_is_not_a_connection_of_a_Classic_device()
    {
        string path = _bluez.AddDevice(Headphones, "WH-1000XM5", connected: true);
        _bluez.Add(path, "org.bluez.Bearer.BREDR1", new() { ["Connected"] = false });
        await WatchAsync();
        Assert.False(_listed[path].IsConnected);

        _bluez.Set(path, "Connected", true, "org.bluez.Bearer.BREDR1");
        await Until(() => _listed[path].IsConnected);
    }

    [Fact]
    public async Task Reports_the_adapter()
    {
        using var adapter = new BluetoothAdapterMonitor(_bus);
        await adapter.StartAsync();
        Assert.Equal(BluetoothAvailability.On, adapter.Availability);
        Assert.Equal("00:00:5E:00:53:01", adapter.AdapterAddress);

        _bluez.Set(FakeBlueZ.Adapter, "Powered", false, FakeBlueZ.AdapterInterface);
        await Until(() => adapter.Availability == BluetoothAvailability.Off);
        _bluez.Remove(FakeBlueZ.Adapter, FakeBlueZ.AdapterInterface);
        await Until(() => adapter.Availability == BluetoothAvailability.NoAdapter);
    }

    // --- The channel

    private async Task<(PairedSonyDevice Device, SimulatedDevice Simulated)> HeadphonesAsync()
    {
        string path = _bluez.AddDevice(Headphones, "WH-1000XM5", connected: true, services: [BlueZDevice.AudioSink.ToString(), Gen2]);
        var simulated = SimulatedProfiles.OverEarGen2("WH-1000XM5");
        _bluez.Services[(path, Gen2)] = simulated.Connect;
        await WatchAsync();
        return (_listed[path], simulated);
    }

    [Fact]
    public async Task A_session_runs_over_the_socket_BlueZ_hands_over()
    {
        var (device, simulated) = await HeadphonesAsync();
        await using var connection = new DeviceConnection(device, TestSupport.FastConnection);
        connection.Start();
        await Until(() => connection.State == ConnectionState.Connected);

        Assert.Equal(TransportKind.Rfcomm, connection.Transport!.Kind);
        Assert.NotEmpty(simulated.Received);
        var options = _bluez.Profiles[Gen2].Options;
        Assert.Equal("client", options["Role"].GetString());
        Assert.True(options["RequireAuthentication"].GetBool());

        // Connecting again uses the profile that is registered already.
        await connection.DisconnectAsync();
        await connection.ConnectAsync();
        Assert.Equal(ConnectionState.Connected, connection.State);
        Assert.Single(_bluez.Calls, c => c == $"RegisterProfile {Gen2}");
    }

    /// <summary>BlueZ has a copy of the socket, so only closing ours would keep other apps from connecting.</summary>
    [Fact]
    public async Task Closing_the_channel_ends_it_for_the_device()
    {
        var (device, _) = await HeadphonesAsync();
        var end = new RecordingEnd();
        _bluez.Services[(device.Id, Gen2)] = () => end;

        var opened = await device.OpenControlTransportAsync(TestContext.Current.CancellationToken);
        Assert.False(end.Closed.Task.IsCompleted);
        await opened.Transport.DisposeAsync();

        await end.Closed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("org.bluez.Error.Failed", "br-connection-refused", typeof(DBusErrorReplyException))] // reported as "another app may be using it"
    [InlineData("org.bluez.Error.InProgress", "br-connection-busy", typeof(ControlChannelException))]
    [InlineData("org.bluez.Error.Failed", "br-connection-page-timeout", typeof(ControlChannelException))]
    [InlineData("org.bluez.Error.NotAvailable", "br-connection-profile-unavailable", typeof(ControlServiceNotFoundException))]
    public async Task Explains_why_a_channel_did_not_open(string error, string message, Type expected)
    {
        var (device, _) = await HeadphonesAsync();
        _bluez.ConnectError = (error, message);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => device.OpenControlTransportAsync(TestContext.Current.CancellationToken));
        Assert.IsType(expected, ex);
    }

    [Fact]
    public async Task Says_so_when_another_program_has_the_service()
    {
        var (device, _) = await HeadphonesAsync();
        _bluez.Profiles[Gen2] = (":0.0", "/other", []);
        var ex = await Assert.ThrowsAsync<ControlChannelException>(() => device.OpenControlTransportAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Another program", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_can_open_the_channel_itself()
    {
        string path = _bluez.AddDevice(Soundbar, "HT-MT300", connected: true);
        string stranger = _bluez.AddDevice("00:00:5E:00:53:10", "Somebody's phone", connected: true);
        await WatchAsync();
        await Until(() => _bluez.Profiles.ContainsKey(Host));
        var options = _bluez.Profiles[Host].Options;
        Assert.Equal(("server", "com.sony.songpal.tandem"), (options["Role"].GetString(), options["Name"].GetString()));

        var refused = new RecordingEnd();
        await _bluez.OpenChannelAsync(stranger, Host, refused);
        await refused.Closed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        await _bluez.OpenChannelAsync(path, Host, SimulatedMusicCentre.TandemSoundbar().Connect());
        await using var connection = new DeviceConnection(_listed[path], TestSupport.FastConnection);
        connection.Start();
        await Until(() => connection.State == ConnectionState.Connected);
        Assert.Equal(ControlProtocol.MusicCentreTandem, connection.Transport!.Protocol);
    }

    /// <summary>
    /// BlueZ reports changes right before it hands over a socket, so both can arrive in one read.
    /// Tmds.DBus.Protocol 0.94.1 lost the socket then, and closed the connection.
    /// </summary>
    [Fact]
    public async Task A_socket_can_arrive_together_with_other_messages()
    {
        string path = _bluez.AddDevice(Soundbar, "HT-MT300", connected: true);
        await WatchAsync();
        await Until(() => _bluez.Profiles.ContainsKey(Host));
        for (int i = 0; i < 100; i++)
        {
            for (int change = 0; change < 5; change++) _bluez.Set(path, "RSSI", (short)-change);
            await _bluez.OpenChannelAsync(path, Host, new RecordingEnd());
        }
    }

    [Fact]
    public async Task Survives_a_restart_of_BlueZ()
    {
        var (device, simulated) = await HeadphonesAsync();
        await (await device.OpenControlTransportAsync(TestContext.Current.CancellationToken)).Transport.DisposeAsync();
        await _bluez.DisposeAsync();
        await Until(() => _listed.IsEmpty);

        _bluez = await FakeBlueZ.StartAsync(_daemon.Address);
        string path = _bluez.AddDevice(Headphones, "WH-1000XM5", connected: true, services: [Gen2]);
        _bluez.Services[(path, Gen2)] = simulated.Connect;
        await Until(() => _listed.ContainsKey(path));
        await (await _listed[path].OpenControlTransportAsync(TestContext.Current.CancellationToken)).Transport.DisposeAsync();
        Assert.Contains(Gen2, _bluez.Profiles.Keys);
    }

    [Fact]
    public async Task Without_BlueZ_there_is_no_adapter_until_it_starts()
    {
        await _bluez.DisposeAsync();
        using var adapter = new BluetoothAdapterMonitor(_bus);
        await adapter.StartAsync();
        Assert.Equal(BluetoothAvailability.NoAdapter, adapter.Availability);

        _bluez = await FakeBlueZ.StartAsync(_daemon.Address);
        await Until(() => adapter.Availability == BluetoothAvailability.On);
    }

    [Fact]
    public async Task Falls_back_to_the_Bluetooth_LE_service()
    {
        string path = _bluez.AddDevice("5B:00:00:00:00:01", "LE_WH-1000XM5", connected: true, classic: false);
        var family = ControlServiceIds.GattFamilies[0];
        string service = $"{path}/service0001", write = $"{service}/char0002", notify = $"{service}/char0003", length = $"{service}/char0004";
        _bluez.Add(service, "org.bluez.GattService1", new() { ["UUID"] = family.Service.ToString(), ["Device"] = new ObjectPath(path) });
        foreach (var (characteristic, id) in new[] { (write, family.HostToDevice), (notify, family.DeviceToHost), (length, ControlServiceIds.GattWritableLength) })
            _bluez.Add(characteristic, "org.bluez.GattCharacteristic1", new() { ["UUID"] = id.ToString(), ["Service"] = new ObjectPath(service), ["MTU"] = (ushort)247 });
        _bluez.CharacteristicValues[length] = [40, 0];
        var written = new ConcurrentQueue<byte[]>();
        _bluez.CharacteristicWrites[write] = written.Enqueue;
        await WatchAsync();

        var opened = await _listed[path].OpenControlTransportAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TransportKind.Gatt, opened.Kind);
        await opened.Transport.WriteAsync(new byte[100], TestContext.Current.CancellationToken);
        Assert.Equal([40, 40, 20], written.Select(w => w.Length));

        // The same bytes twice in a row are two notifications.
        _bluez.Set(notify, "Value", VariantValue.Array(new byte[] { 1, 2, 3 }), "org.bluez.GattCharacteristic1");
        _bluez.Set(notify, "Value", VariantValue.Array(new byte[] { 1, 2, 3 }), "org.bluez.GattCharacteristic1");
        var buffer = new byte[16];
        for (int i = 0; i < 2; i++) Assert.Equal(3, await opened.Transport.ReadAsync(buffer, TestContext.Current.CancellationToken));

        _bluez.Set(path, "Connected", false);
        Assert.Equal(0, await opened.Transport.ReadAsync(buffer, TestContext.Current.CancellationToken));
        await opened.Transport.DisposeAsync();
        Assert.True(_bluez.WasCalled("StopNotify char0003"));
    }

    // --- Fast Pair

    private static Dictionary<string, VariantValue> Advert(string data, short rssi) => new()
    {
        ["RSSI"] = rssi,
        ["ServiceData"] = new Dict<string, VariantValue> { ["0000fe2c-0000-1000-8000-00805f9b34fb"] = VariantValue.Array(Convert.FromHexString(data)) }.AsVariantValue(),
    };

    [Fact]
    public async Task Finds_and_pairs_a_device_that_advertises()
    {
        string path = FakeBlueZ.DevicePath(Headphones);
        _bluez.SearchStarted = transport =>
        {
            if (transport == "le")
            {
                _bluez.AddDevice("5B:00:00:00:00:02", null, paired: false, classic: false, more: Advert("0A1B2C", -90)); // too far away
                _bluez.AddDevice("5B:00:00:00:00:03", null, paired: false, classic: false, more: Advert("00112233445566", -40)); // not in pairing mode
                _bluez.AddDevice("5B:00:00:00:00:04", null, paired: false, classic: false, more: Advert("D1E2F3", -40));
                return;
            }
            _bluez.AddDevice("00:00:5E:00:53:11", "Television", paired: false, more: new() { ["RSSI"] = (short)-40 });
            _bluez.AddDevice(Headphones, "WH-1000XM5", paired: false, more: new() { ["RSSI"] = (short)-40 });
        };
        _bluez.Pairing = async device =>
        {
            if (!await _bluez.AskAgentAsync(device, 4711)) return "org.bluez.Error.AuthenticationRejected";
            _bluez.Set(device, "Paired", true);
            return null;
        };
        await WatchAsync();
        using var nearby = new BlueZNearbyDevices(_bus, pause: TimeSpan.FromMilliseconds(100));
        var adverts = new ConcurrentQueue<FastPairAdvertisement>();
        nearby.DiscoverableDeviceSeen += adverts.Enqueue;
        nearby.StartScanning();
        await Until(() => !adverts.IsEmpty);
        nearby.StopScanning();
        Assert.All(adverts, a => Assert.Equal("D1E2F3", a.ModelId));

        var found = await nearby.FindAsync(adverts.First(), "WH-1000XM5", TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal((path, "WH-1000XM5", "D1E2F3"), (found?.Id, found?.Name, found?.FastPairModelId));

        var refused = await nearby.PairAsync(path, _ => Task.FromResult(false));
        Assert.Equal((false, "Not paired, because the numbers weren't the same."), (refused.IsPaired, refused.Problem));

        string? shown = null;
        Assert.True((await nearby.PairAsync(path, pin => { shown = pin; return Task.FromResult(true); })).IsPaired);
        Assert.Equal("004711", shown);
        await Until(() => _listed.ContainsKey(path) && _bluez.WasCalled($"Connect {path[(path.LastIndexOf('/') + 1)..]}"));
        Assert.True(_bluez.Get(path, "Trusted").GetBool());
    }

    [Fact]
    public async Task Looks_again_for_a_device_BlueZ_has_forgotten()
    {
        await WatchAsync();
        string path = FakeBlueZ.DevicePath(Headphones);
        _bluez.SearchStarted = _ => _bluez.AddDevice(Headphones, "WH-1000XM5", paired: false);
        using var nearby = new BlueZNearbyDevices(_bus);
        Assert.True((await nearby.PairAsync(path, _ => Task.FromResult(false))).IsPaired);
        Assert.True(_bluez.WasCalled("StartDiscovery bredr"));
    }

    [Fact]
    public async Task Pairing_does_not_wait_for_a_search()
    {
        string path = _bluez.AddDevice(Headphones, "WH-1000XM5", paired: false);
        await WatchAsync();
        using var nearby = new BlueZNearbyDevices(_bus);
        var search = nearby.FindAsync(new("D1E2F3", true, 1, null, -40, false), null, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        await Until(() => _bluez.WasCalled("StartDiscovery bredr"));

        Assert.True((await nearby.PairAsync(path, _ => Task.FromResult(true)).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).IsPaired);
        Assert.True(_bluez.Calls.IndexOf("StopDiscovery hci0") < _bluez.Calls.IndexOf("Pair"));
        Assert.Null(await search);
    }

    [Fact]
    public async Task Does_not_search_while_audio_is_connected()
    {
        string path = _bluez.AddDevice(Headphones, "WH-1000XM5", connected: true, services: [BlueZDevice.AudioSink.ToString()]);
        await WatchAsync();
        using var nearby = new BlueZNearbyDevices(_bus, pause: TimeSpan.FromMilliseconds(20));
        nearby.StartScanning();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(_bluez.WasCalled("StartDiscovery le"));

        _bluez.Set(path, "Connected", false);
        await Until(() => _bluez.WasCalled("StartDiscovery le"));
    }

    /// <summary>The device's end of a channel: silent, and it knows when it was closed.</summary>
    private sealed class RecordingEnd : IByteTransport
    {
        public TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            await Closed.Task;
            return 0;
        }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask DisposeAsync()
        {
            Closed.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }
}
