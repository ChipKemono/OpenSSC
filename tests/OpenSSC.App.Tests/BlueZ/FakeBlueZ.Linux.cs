using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Win32.SafeHandles;
using OpenSSC.Core.Transport;
using Tmds.DBus.Protocol;

namespace OpenSSC.AppTests.BlueZ;

/// <summary>A D-Bus daemon of our own, so tests never reach the system's Bluetooth.</summary>
internal sealed class PrivateBus : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("openssc-bus-").FullName;
    private readonly Process _daemon;

    public PrivateBus()
    {
        string config = Path.Combine(_folder, "bus.conf");
        File.WriteAllText(config, $"""
            <busconfig><type>custom</type><listen>unix:path={_folder}/bus</listen><auth>EXTERNAL</auth>
            <policy context="default"><allow send_destination="*" eavesdrop="true"/><allow eavesdrop="true"/><allow own="*"/></policy></busconfig>
            """);
        try
        {
            _daemon = Process.Start(new ProcessStartInfo("dbus-daemon", [$"--config-file={config}", "--print-address", "--nofork"]) { RedirectStandardOutput = true })!;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Directory.Delete(_folder, recursive: true);
            Assert.Skip("dbus-daemon isn't installed");
            throw;
        }
        Address = _daemon.StandardOutput.ReadLine()!;
    }

    public string Address { get; }

    public void Dispose()
    {
        _daemon.Kill();
        _daemon.WaitForExit();
        _daemon.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}

/// <summary>
/// Plays the part of BlueZ, as far as OpenSSC uses it. It answers calls in the way of the real one, and
/// like the real one it keeps a copy of every socket it hands out.
/// </summary>
internal sealed class FakeBlueZ : IPathMethodHandler, IAsyncDisposable
{
    public const string Adapter = "/org/bluez/hci0";
    public const string AdapterInterface = "org.bluez.Adapter1", DeviceInterface = "org.bluez.Device1";
    private const string Properties = "org.freedesktop.DBus.Properties", ObjectManager = "org.freedesktop.DBus.ObjectManager";

    private readonly DBusConnection _connection;
    private readonly Lock _gate = new();
    private readonly SortedDictionary<string, Dictionary<string, Dictionary<string, VariantValue>>> _objects = new(StringComparer.Ordinal);
    private readonly List<Socket> _keptCopies = [];

    private FakeBlueZ(string address) => _connection = new DBusConnection(address);

    public static async Task<FakeBlueZ> StartAsync(string address, bool powered = true)
    {
        var bluez = new FakeBlueZ(address);
        bluez._objects[Adapter] = new() { [AdapterInterface] = new() { ["Address"] = "00:00:5E:00:53:01", ["Powered"] = powered } };
        await bluez._connection.ConnectAsync();
        bluez._connection.AddMethodHandler(bluez);
        await bluez._connection.RequestNameAsync("org.bluez");
        return bluez;
    }

    /// <summary>Every call from OpenSSC, as "Member argument".</summary>
    public List<string> Calls { get; } = [];

    /// <summary>Who registered which service: its path and options by UUID.</summary>
    public Dictionary<string, (string Owner, string Path, Dictionary<string, VariantValue> Options)> Profiles { get; } = [];

    /// <summary>What answers behind a service of a device. Without one the connection is refused.</summary>
    public Dictionary<(string Device, string Service), Func<IByteTransport>> Services { get; } = [];

    /// <summary>The D-Bus error for the next ConnectProfile, instead of an answer.</summary>
    public (string Name, string Message)? ConnectError { get; set; }

    /// <summary>What happens on a call to Pair, with the agent to ask. Returns an error name or null.</summary>
    public Func<string, Task<string?>>? Pairing { get; set; }

    /// <summary>Called when a search starts, with its transport.</summary>
    public Action<string>? SearchStarted { get; set; }

    public Dictionary<string, Action<byte[]>> CharacteristicWrites { get; } = [];
    public Dictionary<string, byte[]> CharacteristicValues { get; } = [];

    private (string Owner, string Path)? _agent;
    private string _searchTransport = "auto";

    public string Path => "/";
    public bool HandlesChildPaths => true;

    // --- The objects

    public static string DevicePath(string address) => $"{Adapter}/dev_{address.Replace(':', '_')}";

    public string AddDevice(string address, string? name, bool paired = true, bool connected = false, bool classic = true, string[]? services = null,
        Dictionary<string, VariantValue>? more = null)
    {
        var values = new Dictionary<string, VariantValue>
        {
            ["Address"] = address, ["AddressType"] = classic ? "public" : "random", ["Adapter"] = new ObjectPath(Adapter),
            ["Paired"] = paired, ["Connected"] = connected, ["ServicesResolved"] = connected, ["UUIDs"] = VariantValue.Array(services ?? []),
        };
        if (name is not null) values["Name"] = values["Alias"] = name;
        if (classic) values["Class"] = 0x240404u;
        foreach (var (key, value) in more ?? []) values[key] = value;
        Add(DevicePath(address), DeviceInterface, values);
        return DevicePath(address);
    }

    public void Add(string path, string name, Dictionary<string, VariantValue> values)
    {
        lock (_gate)
        {
            if (!_objects.TryGetValue(path, out var interfaces)) _objects[path] = interfaces = [];
            interfaces[name] = values;
        }
        using var writer = _connection.GetMessageWriter();
        writer.WriteSignalHeader(null, "/", ObjectManager, "InterfacesAdded", "oa{sa{sv}}");
        writer.WriteObjectPath(path);
        var start = writer.WriteDictionaryStart();
        writer.WriteDictionaryEntryStart();
        writer.WriteString(name);
        writer.WriteDictionary(values);
        writer.WriteDictionaryEnd(start);
        _connection.TrySendMessage(writer.CreateMessage());
    }

    public void Remove(string path, string name = DeviceInterface)
    {
        lock (_gate) _objects.Remove(path);
        using var writer = _connection.GetMessageWriter();
        writer.WriteSignalHeader(null, "/", ObjectManager, "InterfacesRemoved", "oas");
        writer.WriteObjectPath(path);
        writer.WriteArray(new string[] { name });
        _connection.TrySendMessage(writer.CreateMessage());
    }

    public void Set(string path, string key, VariantValue value, string name = DeviceInterface)
    {
        lock (_gate) _objects[path][name][key] = value;
        using var writer = _connection.GetMessageWriter();
        writer.WriteSignalHeader(null, path, Properties, "PropertiesChanged", "sa{sv}as");
        writer.WriteString(name);
        writer.WriteDictionary(new Dictionary<string, VariantValue> { [key] = value });
        writer.WriteArray(Array.Empty<string>());
        _connection.TrySendMessage(writer.CreateMessage());
    }

    public VariantValue Get(string path, string key, string name = DeviceInterface)
    {
        lock (_gate) return _objects[path][name].GetValueOrDefault(key);
    }

    public bool WasCalled(string call)
    {
        lock (_gate) return Calls.Contains(call);
    }

    // --- The calls

    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        string member = context.Request.MemberAsString!, path = context.Request.PathAsString!, sender = context.Request.SenderAsString!;
        switch (member)
        {
            case "GetManagedObjects":
                ReplyObjects(context);
                return;
            case "RegisterProfile":
            {
                var reader = context.Request.GetBodyReader();
                string profile = reader.ReadObjectPathAsString(), service = reader.ReadString();
                var options = reader.ReadDictionaryOfStringToVariantValue();
                Note($"{member} {service}");
                bool taken;
                lock (_gate) taken = !Profiles.TryAdd(service, (sender, profile, options));
                if (taken) context.ReplyError("org.bluez.Error.NotPermitted", "UUID already registered");
                else Done(context);
                return;
            }
            case "UnregisterProfile":
            {
                string profile = context.Request.GetBodyReader().ReadObjectPathAsString();
                lock (_gate)
                    foreach (var key in Profiles.Where(p => p.Value.Path == profile).Select(p => p.Key).ToList()) Profiles.Remove(key);
                Note($"{member} {profile}");
                Done(context);
                return;
            }
            case "ConnectProfile":
            {
                string service = context.Request.GetBodyReader().ReadString();
                Note($"{member} {service}");
                Later(context, () => ConnectProfileAsync(path, service));
                return;
            }
            case "RegisterAgent":
                _agent = (sender, context.Request.GetBodyReader().ReadObjectPathAsString());
                Done(context);
                return;
            case "UnregisterAgent":
                _agent = null;
                Done(context);
                return;
            case "Pair":
                Note(member);
                Later(context, async () => Pairing is null ? null : await Pairing(path) is { } error ? (error, "failed") : null);
                return;
            case "Set":
            {
                var reader = context.Request.GetBodyReader();
                string name = reader.ReadString(), key = reader.ReadString();
                var value = reader.ReadVariantValue();
                Note($"Set {key} {value}");
                Done(context);
                Set(path, key, value, name);
                return;
            }
            case "SetDiscoveryFilter":
                _searchTransport = context.Request.GetBodyReader().ReadDictionaryOfStringToVariantValue()["Transport"].GetString();
                Done(context);
                return;
            case "StartDiscovery":
                Note($"{member} {_searchTransport}");
                Done(context);
                SearchStarted?.Invoke(_searchTransport);
                return;
            case "WriteValue":
                var data = context.Request.GetBodyReader().ReadArrayOfByte();
                Done(context);
                CharacteristicWrites[path](data);
                return;
            case "ReadValue":
                using (var writer = context.CreateReplyWriter("ay"))
                {
                    writer.WriteArray(CharacteristicValues[path]);
                    context.Reply(writer.CreateMessage());
                }
                return;
            case "StopDiscovery" or "Connect" or "StartNotify" or "StopNotify":
                Note($"{member} {path[(path.LastIndexOf('/') + 1)..]}");
                Done(context);
                return;
            default:
                context.ReplyUnknownMethodError();
                return;
        }
    }

    private void Note(string call)
    {
        lock (_gate) Calls.Add(call);
    }

    private static void Done(MethodContext context)
    {
        using var writer = context.CreateReplyWriter(null!);
        context.Reply(writer.CreateMessage());
    }

    /// <summary>Answers when the work is done, and lets other calls through meanwhile.</summary>
    private static async void Later(MethodContext context, Func<Task<(string Name, string Message)?>> work)
    {
        context.DisposesAsynchronously = true;
        using (context)
        {
            (string Name, string Message)? error;
            try { error = await work(); }
            catch (DBusErrorReplyException ex) { error = ("org.bluez.Error.Failed", ex.Message); }
            if (error is { } e) context.ReplyError(e.Name, e.Message);
            else Done(context);
        }
    }

    private void ReplyObjects(MethodContext context)
    {
        using var writer = context.CreateReplyWriter("a{oa{sa{sv}}}");
        lock (_gate)
        {
            var objects = writer.WriteDictionaryStart();
            foreach (var (path, interfaces) in _objects)
            {
                writer.WriteDictionaryEntryStart();
                writer.WriteObjectPath(path);
                var start = writer.WriteDictionaryStart();
                foreach (var (name, values) in interfaces)
                {
                    writer.WriteDictionaryEntryStart();
                    writer.WriteString(name);
                    writer.WriteDictionary(values);
                }
                writer.WriteDictionaryEnd(start);
            }
            writer.WriteDictionaryEnd(objects);
        }
        context.Reply(writer.CreateMessage());
    }

    private async Task<(string, string)?> ConnectProfileAsync(string device, string service)
    {
        if (ConnectError is { } error)
        {
            ConnectError = null;
            return error;
        }
        if (!Profiles.ContainsKey(service)) return ("org.bluez.Error.NotAvailable", "br-connection-profile-unavailable");
        if (!Services.TryGetValue((device, service), out var open)) return ("org.bluez.Error.Failed", "br-connection-refused");
        await OpenChannelAsync(device, service, open());
        return null;
    }

    /// <summary>Opens a channel to whoever registered the service, from a device's end.</summary>
    public async Task OpenChannelAsync(string device, string service, IByteTransport deviceEnd)
    {
        var (owner, path, _) = Profiles[service];
        var (theirs, ours) = SocketPair();
        lock (_gate) _keptCopies.Add(theirs);
        await _connection.CallMethodAsync(CreateMessage());
        _ = PumpAsync(ours, deviceEnd);

        MessageBuffer CreateMessage()
        {
            using var writer = _connection.GetMessageWriter();
            writer.WriteMethodCallHeader(owner, path, "org.bluez.Profile1", "NewConnection", "oha{sv}");
            writer.WriteObjectPath(device);
            writer.WriteHandle(new SafeFileHandle(theirs.Handle, ownsHandle: false));
            writer.WriteDictionary(new Dictionary<string, VariantValue>());
            return writer.CreateMessage();
        }
    }

    /// <summary>Asks the agent whether the number is the same on both devices.</summary>
    public async Task<bool> AskAgentAsync(string device, uint number)
    {
        try
        {
            await _connection.CallMethodAsync(CreateMessage());
            return true;
        }
        catch (DBusErrorReplyException)
        {
            return false;
        }

        MessageBuffer CreateMessage()
        {
            using var writer = _connection.GetMessageWriter();
            writer.WriteMethodCallHeader(_agent!.Value.Owner, _agent.Value.Path, "org.bluez.Agent1", "RequestConfirmation", "ou");
            writer.WriteObjectPath(device);
            writer.WriteUInt32(number);
            return writer.CreateMessage();
        }
    }

    private static (Socket, Socket) SocketPair()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"openssc-{Guid.NewGuid():N}");
        using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(path));
        listener.Listen();
        var one = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        one.Connect(new UnixDomainSocketEndPoint(path));
        return (one, listener.Accept());
    }

    private static async Task PumpAsync(Socket socket, IByteTransport device)
    {
        async Task ToDevice()
        {
            var buffer = new byte[1024];
            try
            {
                while (await socket.ReceiveAsync(buffer.AsMemory()) is > 0 and var n) await device.WriteAsync(buffer.AsMemory(0, n), CancellationToken.None);
            }
            catch (SocketException) { }
            await device.DisposeAsync();
        }
        async Task ToHost()
        {
            var buffer = new byte[1024];
            try
            {
                while (await device.ReadAsync(buffer, CancellationToken.None) is > 0 and var n) await socket.SendAsync(buffer.AsMemory(0, n));
                socket.Shutdown(SocketShutdown.Both);
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
        }
        await Task.WhenAll(ToDevice(), ToHost());
        socket.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        _connection.Dispose();
        foreach (var copy in _keptCopies) copy.Dispose();
        return ValueTask.CompletedTask;
    }
}
