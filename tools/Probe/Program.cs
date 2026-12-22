// Developer probe: sends raw messages on a paired device's Sony control channel and prints every reply.
//
//   dotnet run --project tools/Probe -- "<device name>" <table>:<hex payload> ... [waitN]
//
// <table> is the frame type: 0C (table 1) or 0E (table 2). "waitN" listens for N seconds.
// Example: dotnet run --project tools/Probe -- "WH-1000XM5" 0C:0000 0C:0600 0E:0600 wait5
// Close OpenSSC first: a device accepts one control client at a time.
using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Link;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

if (args.Length < 2)
{
    Console.WriteLine("usage: Probe \"<device name>\" <table>:<hex payload> ... [waitN]");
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
var opened = await RfcommTransport.ConnectAsync(device, CancellationToken.None);
Console.WriteLine($"Opened {opened.Description}, generation {(int?)opened.Generation} service");

await using var link = new FrameLink(opened.Transport, device.Name);
link.FrameReceived += frame => Console.WriteLine($"  RX {frame.Type:X2} {Convert.ToHexString(frame.Payload)}");
link.Start();
await Task.Delay(300); // devices may ignore the very first frame after the channel opens

foreach (var argument in args.Skip(1))
{
    if (argument.StartsWith("wait", StringComparison.OrdinalIgnoreCase))
    {
        int seconds = int.Parse(argument[4..]);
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

internal sealed class ConsoleSink : ILogSink
{
    public void Write(DateTime time, LogLevel level, string message)
    {
        if (level >= LogLevel.Warn) Console.WriteLine($"[{level}] {message}");
    }
}
