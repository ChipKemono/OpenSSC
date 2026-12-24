using System.Globalization;
using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Core.Diagnostics;
using Tmds.DBus.Protocol;

namespace OpenSSC.Bluetooth.FastPair;

/// <summary>Pairs a device through BlueZ, the way the desktop's Bluetooth settings would.</summary>
internal static class BluetoothPairing
{
    private const string AgentPath = "/io/github/openssc/agent";
    private const string AgentManagerInterface = "org.bluez.AgentManager1";

    /// <summary>Legacy Sony devices that ask for a PIN use 0000.</summary>
    private const string LegacyPin = "0000";

    /// <summary>Call it for one device at a time.</summary>
    public static async Task<PairingResult> PairAsync(BlueZBus bus, string path, Func<string, Task<bool>> confirmPin)
    {
        if (bus.Device(path) is not { } device) return new PairingResult(false, "The device is gone. Make sure it is still in pairing mode.");
        if (device.IsPaired) return new PairingResult(true);

        // BlueZ asks the agent of whoever started the pairing, so the desktop's own agent stays out of it.
        var agent = new Agent(confirmPin);
        bus.Publish(agent);
        try
        {
            await bus.CallAsync(BlueZBus.Manager, AgentManagerInterface, "RegisterAgent", "os", static (ref MessageWriter w) =>
            {
                w.WriteObjectPath(AgentPath);
                w.WriteString("DisplayYesNo");
            }).ConfigureAwait(false);
            await bus.CallAsync(path, BlueZBus.DeviceInterface, "Pair").ConfigureAwait(false);
            Log.Info($"Pairing {device.Name}: paired");
        }
        catch (DBusErrorReplyException ex) when (ex.ErrorName == "org.bluez.Error.AlreadyExists")
        {
            Log.Info($"Pairing {device.Name}: it was paired already");
        }
        catch (DBusErrorReplyException ex)
        {
            Log.Info($"Pairing {device.Name}: {ex.Message}");
            return new PairingResult(false, agent.UserSaidNo ? "Not paired, because the numbers weren't the same." : Describe(ex.ErrorName));
        }
        finally
        {
            try { await bus.CallAsync(BlueZBus.Manager, AgentManagerInterface, "UnregisterAgent", "o", static (ref MessageWriter w) => w.WriteObjectPath(AgentPath)).ConfigureAwait(false); }
            catch (DBusExceptionBase) { /* it wasn't registered */ }
            bus.Unpublish(AgentPath);
        }

        ConnectAsync(bus, path).LogFailure($"Connecting {device.Name} after pairing");
        return new PairingResult(true);
    }

    /// <summary>Unlike Windows, BlueZ doesn't connect a device it has paired, nor let it connect by itself until it is trusted.</summary>
    private static async Task ConnectAsync(BlueZBus bus, string path)
    {
        await bus.SetAsync(path, BlueZBus.DeviceInterface, "Trusted", true).ConfigureAwait(false);
        await bus.CallAsync(path, BlueZBus.DeviceInterface, "Connect").ConfigureAwait(false);
    }

    private static string Describe(string error) => error switch
    {
        "org.bluez.Error.ConnectionAttemptFailed" or "org.bluez.Error.AuthenticationRejected" or "org.bluez.Error.AuthenticationCanceled" =>
            "The device didn't accept. Make sure it is still in pairing mode.",
        "org.bluez.Error.AuthenticationTimeout" => "The device took too long to answer. Make sure it is still in pairing mode.",
        "org.bluez.Error.InProgress" => "This device is already being paired.",
        _ => "Couldn't pair. Make sure the device is still in pairing mode, or pair it in Bluetooth settings.",
    };

    /// <summary>Answers BlueZ's questions during pairing.</summary>
    private sealed class Agent(Func<string, Task<bool>> confirmPin) : IPathMethodHandler
    {
        public bool UserSaidNo { get; private set; }
        public string Path => AgentPath;
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            switch (context.Request.MemberAsString)
            {
                case "RequestConfirmation":
                    var reader = context.Request.GetBodyReader();
                    reader.ReadObjectPathAsString();
                    string pin = reader.ReadUInt32().ToString("D6", CultureInfo.InvariantCulture);
                    // The answer takes as long as the user does, and other messages must get through meanwhile.
                    context.DisposesAsynchronously = true;
                    AskAsync(context, pin).LogFailure("Asking about the pairing number");
                    break;
                case "RequestPinCode":
                    using (var writer = context.CreateReplyWriter("s"))
                    {
                        writer.WriteString(LegacyPin);
                        context.Reply(writer.CreateMessage());
                    }
                    break;
                case "RequestAuthorization" or "AuthorizeService" or "DisplayPinCode" or "DisplayPasskey" or "Cancel" or "Release":
                    context.ReplyDone();
                    break;
                default: // such as RequestPasskey: a device with a number to type in is not one of these
                    context.ReplyError("org.bluez.Error.Rejected", "Not supported");
                    break;
            }
            return ValueTask.CompletedTask;
        }

        private async Task AskAsync(MethodContext context, string pin)
        {
            using (context)
            {
                bool same = false;
                try { same = await confirmPin(pin).ConfigureAwait(false); }
                catch (Exception ex) { Log.Error("Asking about the pairing number", ex); }
                UserSaidNo = !same;
                if (same) context.ReplyDone();
                else context.ReplyError("org.bluez.Error.Rejected", "The numbers differ");
            }
        }
    }
}
