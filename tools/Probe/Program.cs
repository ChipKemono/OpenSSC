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
    Console.WriteLine("       Probe \"<device name>\" listen [<table>:<hex payload> ...] [waitN]");
    return 1;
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
Console.WriteLine($"{device.Name}: {device.ConnectionStatus}");

if (args[1].Equals("services", StringComparison.OrdinalIgnoreCase))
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

// "try=<uuid>" connects to that service, whatever it is.
Guid? tried = args[1].StartsWith("try=", StringComparison.OrdinalIgnoreCase) ? Guid.Parse(args[1][4..]) : null;
bool listen = args[1].Equals("listen", StringComparison.OrdinalIgnoreCase);
using var listener = new MusicCentreListener();
var opened = tried is { } uuid
    ? new OpenedTransport(await RfcommTransport.ConnectToServiceAsync(device, uuid, CancellationToken.None), default, null, $"service {uuid}")
    : listen ? await WaitForDeviceAsync() : await RfcommTransport.ConnectAsync(device, CancellationToken.None);
if (opened is null)
{
    Console.WriteLine("The device didn't open a channel.");
    return 1;
}
Console.WriteLine($"Opened {opened.Description}, protocol {opened.Protocol}{(opened.Generation is { } generation ? $" generation {(int)generation}" : "")}");

await using var link = new FrameLink(opened.Transport, device.Name);
link.FrameReceived += frame => Console.WriteLine($"  RX {frame.Type:X2} {Convert.ToHexString(frame.Payload)}");
link.Start();
await Task.Delay(300); // devices may ignore the very first frame after the channel opens

foreach (var argument in args.Skip(listen || tried is not null ? 2 : 1))
{
    if (argument.StartsWith("wait", StringComparison.OrdinalIgnoreCase))
    {
        int seconds = int.Parse(argument[4..], CultureInfo.InvariantCulture);
        Console.WriteLine($"-- waiting {seconds}s");
        await Task.Delay(seconds * 1000);
        continue;
    }
    var parts = argument.Split(':');
    byte type = Convert.ToByte(parts[0], 16);
    var payload = Convert.FromHexString(parts[1]);
    bool acknowledged = await link.SendAsync(type, payload);
    Console.WriteLine($"TX {type:X2} {parts[1]}{(acknowledged ? "" : "  (no acknowledgement)")}");
    await Task.Delay(400);
}
await Task.Delay(800);
return 0;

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

internal sealed class ConsoleSink : ILogSink
{
    public void Write(DateTime time, LogLevel level, string message)
    {
        if (level >= LogLevel.Info) Console.WriteLine($"[{level}] {message}");
    }
}
