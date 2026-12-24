using System.Net.Sockets;
using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using Tmds.DBus.Protocol;

namespace OpenSSC.Bluetooth.BlueZ;

/// <summary>
/// RFCOMM channels through BlueZ. OpenSSC registers the service it wants to use as a "profile", asks
/// BlueZ to connect it, and BlueZ hands over the open socket. BlueZ looks up the channel number and
/// takes care of encryption. A service can be registered by one program at a time.
/// </summary>
internal sealed class BlueZProfiles(BlueZBus bus)
{
    private const string ManagerInterface = "org.bluez.ProfileManager1";
    private const string PathPrefix = "/io/github/openssc/profile/";

    private readonly SemaphoreSlim _registering = new(1, 1);
    private readonly Dictionary<Guid, int> _registered = [];
    private readonly HashSet<Guid> _published = [];
    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid Service, string Device), TaskCompletionSource<RfcommTransport>> _awaited = [];

    /// <summary>Opens a channel to a service of a device.</summary>
    public async Task<RfcommTransport> ConnectAsync(BlueZDevice device, Guid service, CancellationToken ct)
    {
        await RegisterClientAsync(service, ct).ConfigureAwait(false);

        var key = (service, device.Path);
        var opened = new TaskCompletionSource<RfcommTransport>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) _awaited[key] = opened;
        try
        {
            // BlueZ answers after it has handed over the socket.
            await bus.CallAsync(device.Path, BlueZBus.DeviceInterface, "ConnectProfile", "s", (ref MessageWriter w) => w.WriteString(service.ToString()), ct).ConfigureAwait(false);
            return await opened.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // It can still have arrived just now, and nobody will take it. One that arrives later is refused.
            lock (_gate)
                if (_awaited.TryGetValue(key, out var mine) && mine == opened) _awaited.Remove(key);
            if (!opened.TrySetCanceled(CancellationToken.None) && opened.Task.IsCompletedSuccessfully) await opened.Task.Result.DisposeAsync().ConfigureAwait(false);
            if (ex is DBusErrorReplyException refused) throw Explain(refused, device.Name);
            throw;
        }
    }

    private async Task RegisterClientAsync(Guid service, CancellationToken ct)
    {
        await _registering.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            int epoch = bus.Epoch;
            if (_registered.TryGetValue(service, out int when) && when == epoch) return;
            string path = PathPrefix + service.ToString("N");
            if (_published.Add(service)) bus.Publish(new ProfileObject(path, (device, channel) => HandOver(service, device, channel)));
            await RegisterAsync(path, service, new()
            {
                ["Name"] = "OpenSSC",
                ["Role"] = "client",
                ["RequireAuthentication"] = true, // asks for an encrypted link
                ["AutoConnect"] = false,
            }, ct).ConfigureAwait(false);
            _registered[service] = epoch;
        }
        catch (DBusErrorReplyException ex) when (ex.ErrorName == "org.bluez.Error.NotPermitted")
        {
            throw new ControlChannelException("Another program on this PC, or a second OpenSSC, is using the settings connection. Close it first.", ex);
        }
        finally
        {
            _registering.Release();
        }
    }

    /// <summary>Offers a service that devices can connect to.</summary>
    /// <param name="arrived">Gets the path of the device and the channel it opened, on the thread that reads from the bus.</param>
    public async Task OfferAsync(Guid service, string name, Action<string, RfcommTransport> arrived)
    {
        string path = PathPrefix + service.ToString("N");
        bus.Unpublish(path);
        bus.Publish(new ProfileObject(path, (device, channel) =>
        {
            arrived(device, channel);
            return true;
        }));
        await RegisterAsync(path, service, new()
        {
            ["Name"] = name,
            ["Role"] = "server",
            ["Channel"] = (ushort)0, // any free one
            ["RequireAuthentication"] = true, // only paired devices, encrypted
            ["RequireAuthorization"] = false, // no question to the user: only listed devices are kept anyway
        }, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Stops offering a service. BlueZ may not have it any more, so an error means nothing.</summary>
    public void Withdraw(Guid service) =>
        IgnoreErrorsAsync(bus.CallAsync(BlueZBus.Manager, ManagerInterface, "UnregisterProfile", "o",
            (ref MessageWriter w) => w.WriteObjectPath(PathPrefix + service.ToString("N")))).LogFailure("Withdrawing a Bluetooth service");

    private static async Task IgnoreErrorsAsync(Task call)
    {
        try { await call.ConfigureAwait(false); }
        catch (DBusExceptionBase) { }
    }

    private Task RegisterAsync(string path, Guid service, Dictionary<string, VariantValue> options, CancellationToken ct) =>
        bus.CallAsync(BlueZBus.Manager, ManagerInterface, "RegisterProfile", "osa{sv}", (ref MessageWriter w) =>
        {
            w.WriteObjectPath(path);
            w.WriteString(service.ToString());
            w.WriteDictionary(options);
        }, ct);

    private bool HandOver(Guid service, string device, RfcommTransport channel)
    {
        lock (_gate) return _awaited.Remove((service, device), out var awaited) && awaited.TrySetResult(channel);
    }

    /// <summary>What BlueZ's error means for the user. One that isn't known here goes to the log as it is.</summary>
    private static Exception Explain(DBusErrorReplyException error, string? name)
    {
        string message = error.ErrorMessage ?? "";
        if (error.ErrorName is "org.bluez.Error.NotAvailable" or "org.bluez.Error.BREDR.ProfileUnavailable" || message.Contains("profile-unavailable", StringComparison.Ordinal))
            return new ControlServiceNotFoundException($"{name} doesn't offer the Sony settings service over Bluetooth Classic.");
        if (error.ErrorName is "org.bluez.Error.InProgress" || message.Contains("busy", StringComparison.Ordinal))
            return new ControlChannelException("Bluetooth is busy connecting this device.", error);
        if (error.ErrorName is "org.bluez.Error.NotReady" || message.Contains("adapter-not-powered", StringComparison.Ordinal))
            return new ControlChannelException("Bluetooth is off.", error);
        if (message.Contains("page-timeout", StringComparison.Ordinal) || message.Contains("host", StringComparison.OrdinalIgnoreCase))
            return new ControlChannelException("The device couldn't be reached.", error);
        return error;
    }

    /// <summary>The object BlueZ calls when a channel opens or has to close.</summary>
    /// <param name="accept">Says whether the channel is wanted.</param>
    private sealed class ProfileObject(string path, Func<string, RfcommTransport, bool> accept) : IPathMethodHandler
    {
        private readonly Lock _gate = new();
        private readonly Dictionary<string, RfcommTransport> _open = [];

        public string Path => path;
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            switch (context.Request.MemberAsString)
            {
                case "NewConnection":
                    var reader = context.Request.GetBodyReader();
                    string device = reader.ReadObjectPathAsString();
                    var channel = new RfcommTransport(new Socket(reader.ReadHandle<SafeSocketHandle>()!));
                    lock (_gate) _open[device] = channel;
                    if (accept(device, channel)) context.ReplyDone();
                    else
                    {
                        channel.Close();
                        context.ReplyError("org.bluez.Error.Rejected", "Nobody is waiting for this channel");
                    }
                    break;
                case "RequestDisconnection":
                    string leaving = context.Request.GetBodyReader().ReadObjectPathAsString();
                    RfcommTransport? open;
                    lock (_gate) _open.Remove(leaving, out open);
                    open?.Close();
                    context.ReplyDone();
                    break;
                case "Release":
                    context.ReplyDone();
                    break;
                default:
                    context.ReplyUnknownMethodError();
                    break;
            }
            return ValueTask.CompletedTask;
        }
    }
}
