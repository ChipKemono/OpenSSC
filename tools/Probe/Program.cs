using System.Globalization;
// Developer probe: sends raw messages on a paired device's Sony control channel and prints every reply.
//
//   dotnet run --project tools/Probe -- "<device name>" <table>:<hex payload> ... [waitN]
//
// <table> is the frame type: 0C (table 1) or 0E (table 2) for Sound Connect devices, 00 (Tandem) or
// 02 (MC1) for Music Centre devices. "waitN" listens for N seconds.
// Example: dotnet run --project tools/Probe -- "WH-1000XM5" 0C:0000 0C:0600 0E:0600 wait5
//
//   dotnet run --project tools/Probe -- "<device name>" services
//
// lists the device's Bluetooth services and marks the ones OpenSSC can use.
//
//   dotnet run --project tools/Probe -- "<device name>" try=<service uuid> [<table>:<hex payload> ...] [waitN]
//
// opens the channel on that service, whatever it is.
//
//   dotnet run --project tools/Probe -- "<device name>" listen [<table>:<hex payload> ...] [waitN]
//
// offers the Music Centre service and waits up to 60 seconds for the device to open the channel.
// Turn the device off and on again if nothing happens.
// Close OpenSSC first: a device accepts one control client at a time.
using OpenSSC.Bluetooth;
using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Link;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

if (args.Length < 2)
{
    Console.WriteLine("usage: Probe \"<device name>\" <table>:<hex payload> ... [waitN]");
    Console.WriteLine("       Probe \"<device name>\" services");
    Console.WriteLine("       Probe \"<device name>\" try=<service uuid> [<table>:<hex payload> ...] [waitN]");
    Console.WriteLine("       Probe \"<device name>\" listen [<table>:<hex payload> ...] [waitN]");
    return 1;
}

bool listen = args[1].Equals("listen", StringComparison.OrdinalIgnoreCase);
bool listServices = args[1].Equals("services", StringComparison.OrdinalIgnoreCase);
Guid? tried = null;
if (args[1].StartsWith("try=", StringComparison.OrdinalIgnoreCase))
{
    if (!Guid.TryParse(args[1][4..], out var uuid)) return Wrong(args[1]);
    tried = uuid;
}

// Everything is read before the channel opens: a device takes one client at a time.
var steps = new List<Step>();
foreach (var argument in args.Skip(listen || listServices || tried is not null ? 2 : 1))
{
    if (Step.Parse(argument) is not { } step) return Wrong(argument);
    steps.Add(step);
}

Log.AddSink(new ConsoleSink());
Log.TraceEnabled = false; // the probe prints traffic itself

var infos = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true));
var info = infos.FirstOrDefault(i => i.Name.Equals(args[0], StringComparison.OrdinalIgnoreCase));
if (info is null)
{
    Console.WriteLine($"No paired device named \"{args[0]}\". Paired: {string.Join(", ", infos.Select(i => i.Name))}");
    return 1;
}

var device = await BluetoothDevice.FromIdAsync(info.Id);
if (device is null)
{
    Console.WriteLine($"Windows can't open \"{info.Name}\". Is Bluetooth on?");
    return 1;
}
Console.WriteLine($"{device.Name}: {device.ConnectionStatus}");

if (listServices)
{
    var found = await device.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
    if (found.Services.Count == 0)
    {
        Console.WriteLine("The device didn't answer; showing what Windows remembers from pairing.");
        found = await device.GetRfcommServicesAsync(BluetoothCacheMode.Cached);
    }
    Console.WriteLine($"{found.Services.Count} RFCOMM services ({found.Error})");
    foreach (var service in found.Services)
        Console.WriteLine($"  {service.ServiceId.Uuid}  {ControlServiceIds.RfcommServices.FirstOrDefault(s => s.Uuid == service.ServiceId.Uuid)}");
    return 0;
}

using var listener = new MusicCentreListener();
using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var opened = tried is { } chosen
    ? new OpenedTransport(await RfcommTransport.ConnectToServiceAsync(device, chosen, limit.Token), default, null, $"service {chosen}")
    : listen ? await WaitForDeviceAsync() : await RfcommTransport.ConnectAsync(device, limit.Token);
if (opened is null)
{
    Console.WriteLine("The device didn't open a channel.");
    return 1;
}
Console.WriteLine($"Opened {opened.Description}, protocol {opened.Protocol}{(opened.Generation is { } generation ? $" generation {(int)generation}" : "")}");

await using var link = new FrameLink(opened.Transport, device.Name)
{
    // As in OpenSSC: a Tandem device that starts over introduces itself with the same message again.
    NeverDuplicate = frame => frame.Type == 0x00 && frame.Payload is [0x00, ..],
};
link.FrameReceived += frame => Console.WriteLine($"  RX {frame.Type:X2} {Convert.ToHexString(frame.Payload)}");
link.Start();
await Task.Delay(300); // devices may ignore the very first frame after the channel opens

foreach (var step in steps)
{
    if (step.Payload is not { } payload)
    {
        Console.WriteLine($"-- waiting {step.Number}s");
        await Task.Delay(step.Number * 1000);
        continue;
    }
    bool acknowledged = await link.SendAsync((byte)step.Number, payload);
    Console.WriteLine($"TX {step.Number:X2} {Convert.ToHexString(payload)}{(acknowledged ? "" : "  (no acknowledgement)")}");
    await Task.Delay(400);
}
await Task.Delay(800);
return 0;

static int Wrong(string argument)
{
    Console.WriteLine($"Can't read \"{argument}\". Messages look like 0C:0600, waits like wait5.");
    return 1;
}

async Task<OpenedTransport?> WaitForDeviceAsync()
{
    listener.Accept(device.BluetoothAddress, () => { });
    Console.WriteLine("Waiting for the device to open a channel…");
    for (int i = 0; i < 240; i++)
    {
        if (listener.Take(device.BluetoothAddress) is { } incoming) return incoming;
        await Task.Delay(250);
    }
    return null;
}

/// <summary>A message to send, with its frame type, or a wait in seconds when there is no payload.</summary>
internal readonly record struct Step(int Number, byte[]? Payload)
{
    public static Step? Parse(string text)
    {
        if (text.StartsWith("wait", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(text[4..], NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds <= 3600 ? new Step(seconds, null) : null;
        if (text.Split(':') is not [var table, var hex] || !byte.TryParse(table, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte type)) return null;
        try { return new Step(type, Convert.FromHexString(hex)); }
        catch (FormatException) { return null; }
    }
}

internal sealed class ConsoleSink : ILogSink
{
    public void Write(DateTime time, LogLevel level, string message)
    {
        if (level >= LogLevel.Info) Console.WriteLine($"[{level}] {message}");
    }
}
