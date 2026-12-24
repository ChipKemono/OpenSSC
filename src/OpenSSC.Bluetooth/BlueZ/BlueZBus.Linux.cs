using OpenSSC.Core.Diagnostics;
using Tmds.DBus.Protocol;

namespace OpenSSC.Bluetooth.BlueZ;

/// <summary>Writes the arguments of a D-Bus call.</summary>
internal delegate void WriteArguments(ref MessageWriter writer);

internal enum BlueZChangeKind
{
    /// <summary>Everything may be different: BlueZ was found, stopped or started again.</summary>
    Reset,
    Added,
    Removed,
    Updated,
}

/// <summary>A change to one interface of one BlueZ object.</summary>
/// <param name="Values">The new values: all of them when it was added, the changed ones when it was updated.</param>
internal readonly record struct BlueZChange(BlueZChangeKind Kind, string Path, string Interface, IReadOnlyDictionary<string, VariantValue> Values)
{
    private static readonly Dictionary<string, VariantValue> None = [];

    public static BlueZChange Reset { get; } = new(BlueZChangeKind.Reset, "", "", None);
    public static BlueZChange Removed(string path, string name) => new(BlueZChangeKind.Removed, path, name, None);
}

/// <summary>
/// The connection to BlueZ, the Linux Bluetooth service, over the D-Bus system bus. Keeps a copy of
/// every object BlueZ publishes (adapters, devices, GATT services), so the state can be read at any
/// time without asking. Follows BlueZ when it stops and starts.
/// </summary>
internal sealed class BlueZBus : IDisposable
{
    public const string Service = "org.bluez";
    public const string Manager = "/org/bluez";
    public const string AdapterInterface = "org.bluez.Adapter1";
    public const string DeviceInterface = "org.bluez.Device1";
    public const string ClassicBearerInterface = "org.bluez.Bearer.BREDR1";
    public const string GattServiceInterface = "org.bluez.GattService1";
    public const string GattCharacteristicInterface = "org.bluez.GattCharacteristic1";

    private const string ObjectManager = "org.freedesktop.DBus.ObjectManager";
    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";

    private static readonly Lazy<BlueZBus> TheSharedOne = new(() => new BlueZBus(DBusAddress.System ?? "unix:path=/run/dbus/system_bus_socket"));

    private readonly DBusConnection _connection;
    private readonly Lock _gate = new();
    private Dictionary<string, Dictionary<string, Dictionary<string, VariantValue>>> _objects = [];
    private Task? _started;

    /// <summary>For tests: any other bus. The app uses <see cref="Shared"/>.</summary>
    public BlueZBus(string address)
    {
        _connection = new DBusConnection(address);
        Profiles = new BlueZProfiles(this);
    }

    /// <summary>One connection for the whole app: BlueZ ties profiles and searches to the connection that asked for them.</summary>
    public static BlueZBus Shared => TheSharedOne.Value;

    public BlueZProfiles Profiles { get; }

    /// <summary>True once the system bus has answered, whether BlueZ runs or not.</summary>
    public bool IsConnected { get; private set; }

    /// <summary>Goes up each time BlueZ starts or stops. What was registered with it before is gone then.</summary>
    public int Epoch { get; private set; }

    /// <summary>Raised in order, on the thread that reads from the bus. Handlers must not wait for a D-Bus answer.</summary>
    public event Action<BlueZChange>? Changed;

    /// <summary>Connects and reads the current state. Later calls wait for the first one.</summary>
    public Task StartAsync()
    {
        lock (_gate) return _started ??= ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        await _connection.ConnectAsync().ConfigureAwait(false);

        // First listen, then ask for the state, so nothing is missed in between.
        await ListenAsync(new MatchRule { Type = MessageType.Signal, Sender = "org.freedesktop.DBus", Interface = "org.freedesktop.DBus", Member = "NameOwnerChanged", Arg0 = Service },
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.ReadString();
                reader.ReadString();
                return reader.ReadString().Length > 0;
            }, OnOwnerChanged).ConfigureAwait(false);
        await ListenAsync(new MatchRule { Type = MessageType.Signal, Sender = Service, Interface = ObjectManager, Member = "InterfacesAdded" },
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (Path: reader.ReadObjectPathAsString(), Interfaces: ReadInterfaces(ref reader));
            }, added => OnAdded(added.Path, added.Interfaces)).ConfigureAwait(false);
        await ListenAsync(new MatchRule { Type = MessageType.Signal, Sender = Service, Interface = ObjectManager, Member = "InterfacesRemoved" },
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (Path: reader.ReadObjectPathAsString(), Interfaces: reader.ReadArrayOfString());
            }, removed => OnRemoved(removed.Path, removed.Interfaces)).ConfigureAwait(false);
        await ListenAsync(new MatchRule { Type = MessageType.Signal, Sender = Service, Interface = PropertiesInterface, Member = "PropertiesChanged" },
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (Path: message.PathAsString ?? "", Interface: reader.ReadString(),
                    Values: reader.ReadDictionaryOfStringToVariantValue(), Gone: reader.ReadArrayOfString());
            }, changed => OnUpdated(changed.Path, changed.Interface, changed.Values, changed.Gone)).ConfigureAwait(false);

        IsConnected = true;
        await LoadAsync().ConfigureAwait(false);
    }

    private async Task ListenAsync<T>(MatchRule rule, MessageValueReader<T> reader, Action<T> handler) =>
        await _connection.AddMatchAsync(rule, reader, (Notification<T> notification) =>
        {
            if (notification.HasValue) handler(notification.Value);
            else if (notification.CompletionReason is { } ex) Log.Error("Lost the connection to the Bluetooth service", ex);
        }, emitOnCapturedContext: false, ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnReaderFailed).ConfigureAwait(false);

    /// <summary>Reads every object. Without BlueZ there are none; it is looked at again when it starts.</summary>
    private async Task LoadAsync()
    {
        try
        {
            // The reader runs in the order in which messages arrive, so signals that come after the answer are applied to it.
            await _connection.CallMethodAsync(CreateCall("/", ObjectManager, "GetManagedObjects"), (message, _) =>
            {
                var objects = new Dictionary<string, Dictionary<string, Dictionary<string, VariantValue>>>();
                var reader = message.GetBodyReader();
                var end = reader.ReadDictionaryStart();
                while (reader.HasNext(end))
                {
                    string path = reader.ReadObjectPathAsString();
                    objects[path] = ReadInterfaces(ref reader);
                }
                lock (_gate) _objects = objects;
                return true;
            }).ConfigureAwait(false);
        }
        catch (DBusErrorReplyException ex)
        {
            Log.Warn($"The Bluetooth service (BlueZ) doesn't answer: {ex.ErrorName}");
        }
        Raise(BlueZChange.Reset);
    }

    private static Dictionary<string, Dictionary<string, VariantValue>> ReadInterfaces(ref Reader reader)
    {
        var interfaces = new Dictionary<string, Dictionary<string, VariantValue>>();
        var end = reader.ReadDictionaryStart();
        while (reader.HasNext(end))
        {
            string name = reader.ReadString();
            interfaces[name] = reader.ReadDictionaryOfStringToVariantValue();
        }
        return interfaces;
    }

    private void OnOwnerChanged(bool running)
    {
        Log.Info($"The Bluetooth service (BlueZ) {(running ? "started" : "stopped")}");
        lock (_gate)
        {
            _objects = [];
            Epoch++;
        }
        if (running) LoadAsync().LogFailure("Reading the state of the Bluetooth service");
        else Raise(BlueZChange.Reset);
    }

    private void OnAdded(string path, Dictionary<string, Dictionary<string, VariantValue>> interfaces)
    {
        lock (_gate)
        {
            if (!_objects.TryGetValue(path, out var known)) _objects[path] = known = [];
            foreach (var (name, values) in interfaces) known[name] = new(values);
        }
        foreach (var (name, values) in interfaces) Raise(new(BlueZChangeKind.Added, path, name, values));
    }

    private void OnRemoved(string path, string[] interfaces)
    {
        lock (_gate)
        {
            if (_objects.TryGetValue(path, out var known))
            {
                foreach (var name in interfaces) known.Remove(name);
                if (known.Count == 0) _objects.Remove(path);
            }
        }
        foreach (var name in interfaces) Raise(BlueZChange.Removed(path, name));
    }

    private void OnUpdated(string path, string name, Dictionary<string, VariantValue> values, string[] gone)
    {
        lock (_gate)
        {
            if (!_objects.TryGetValue(path, out var known) || !known.TryGetValue(name, out var properties)) return;
            foreach (var (key, value) in values) properties[key] = value;
            foreach (var key in gone) properties.Remove(key);
        }
        Raise(new(BlueZChangeKind.Updated, path, name, values));
    }

    private void Raise(BlueZChange change)
    {
        foreach (var handler in Changed?.GetInvocationList().Cast<Action<BlueZChange>>() ?? [])
        {
            // One failing listener must not end the connection for the others.
            try { handler(change); }
            catch (Exception ex) { Log.Error("Handling a change from the Bluetooth service", ex); }
        }
    }

    // --- What is known now

    /// <summary>Every object with this interface, with a copy of its properties.</summary>
    public IReadOnlyList<(string Path, IReadOnlyDictionary<string, VariantValue> Values)> Find(string name)
    {
        lock (_gate)
            return [.. _objects.Where(o => o.Value.ContainsKey(name)).OrderBy(o => o.Key, StringComparer.Ordinal)
                .Select(o => (o.Key, (IReadOnlyDictionary<string, VariantValue>)new Dictionary<string, VariantValue>(o.Value[name])))];
    }

    /// <summary>The adapter to use: the first one that is on, or else the first one.</summary>
    public BlueZAdapter? Adapter
    {
        get
        {
            var all = Find(AdapterInterface).Select(a => BlueZAdapter.From(a.Path, a.Values)).ToList();
            return all.Find(a => a.IsPowered) ?? all.FirstOrDefault();
        }
    }

    public IReadOnlyList<BlueZDevice> Devices
    {
        get { lock (_gate) return [.. _objects.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => BlueZDevice.From(o.Key, o.Value)).OfType<BlueZDevice>()]; }
    }

    public BlueZDevice? Device(string path)
    {
        lock (_gate) return _objects.TryGetValue(path, out var interfaces) ? BlueZDevice.From(path, interfaces) : null;
    }

    /// <summary>Waits until a condition on the state holds. It is checked now and after every change.</summary>
    public async Task WaitUntilAsync(Func<bool> condition, CancellationToken ct)
    {
        var met = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(BlueZChange change)
        {
            if (condition()) met.TrySetResult();
        }
        Changed += Check;
        try
        {
            if (condition()) return;
            await met.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            Changed -= Check;
        }
    }

    // --- Calls

    public Task CallAsync(string path, string name, string member, CancellationToken ct = default) => CallAsync(path, name, member, null, null, ct);

    public Task CallAsync(string path, string name, string member, string? signature, WriteArguments? arguments, CancellationToken ct = default) =>
        _connection.CallMethodAsync(CreateCall(path, name, member, signature, arguments)).WaitAsync(ct);

    public Task<T> CallAsync<T>(string path, string name, string member, string? signature, WriteArguments? arguments,
        MessageValueReader<T> reader, CancellationToken ct = default) =>
        _connection.CallMethodAsync(CreateCall(path, name, member, signature, arguments), reader).WaitAsync(ct);

    public Task SetAsync(string path, string name, string property, VariantValue value, CancellationToken ct = default) =>
        CallAsync(path, PropertiesInterface, "Set", "ssv", (ref MessageWriter writer) =>
        {
            writer.WriteString(name);
            writer.WriteString(property);
            writer.WriteVariant(value);
        }, ct);

    private MessageBuffer CreateCall(string path, string name, string member, string? signature = null, WriteArguments? arguments = null)
    {
        var writer = _connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, path, name, member, signature);
            arguments?.Invoke(ref writer);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }

    /// <summary>Publishes an object of ours that BlueZ calls.</summary>
    public void Publish(IPathMethodHandler handler) => _connection.AddMethodHandler(handler);

    public void Unpublish(string path) => _connection.RemoveMethodHandler(path);

    public void Dispose() => _connection.Dispose();
}

internal static class MethodContextExtensions
{
    /// <summary>Answers a call that has no result.</summary>
    public static void ReplyDone(this MethodContext context)
    {
        if (context.NoReplyExpected) return;
        using var writer = context.CreateReplyWriter(null!);
        context.Reply(writer.CreateMessage());
    }
}
