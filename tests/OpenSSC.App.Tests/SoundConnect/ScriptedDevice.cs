using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;
using OpenSSC.Services;
using OpenSSC.ViewModels;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>
/// A whole device page on a scripted channel and a manual clock. The device answers the handshake
/// and the messages in <paramref name="replies"/> (several for one message with a "|" between), acknowledges the rest, and says nothing more.
/// Use it inside <see cref="SingleThreadContext"/>, which stands in for the UI thread.
/// </summary>
internal sealed class ScriptedDevice(int generation, string capabilities1, string capabilities2 = "", Dictionary<string, string>? replies = null) : IDeviceEndpoint
{
    private readonly Dictionary<string, string> _handshake = new()
    {
        ["T1 0000"] = generation == 2 ? "0100000021000000" : "01000200",
        ["T1 0600"] = List(generation, capabilities1),
        ["T2 0600"] = List(generation, capabilities2),
        ["T1 0401"] = "05010454455354", // "TEST"
        ["T1 0402"] = "050205312E302E30", // "1.0.0"
        ["T1 0403"] = "05033001",
    };

    public string Id => "scripted";
    public string Name => "Scripted";
    public ModelInfo? Model => null;
    public string? Address => null;
    public bool IsConnected => true;
    public event EventHandler? ConnectionChanged { add { } remove { } }
    public event EventHandler? ChannelOffered { add { } remove { } }
    public event EventHandler? NameChanged { add { } remove { } }

    public ManualClock Clock { get; } = new();
    public ScriptedTransport Channel { get; } = new();
    public ScriptedDialogs Dialogs { get; } = new();

    public Task<OpenedTransport> OpenControlTransportAsync(CancellationToken cancellationToken)
    {
        Channel.Script = (channel, frame) =>
        {
            var reply = replies?.GetValueOrDefault(Text(frame)) ?? _handshake.GetValueOrDefault(Text(frame));
            foreach (var message in reply?.Split('|') ?? []) channel.Send(frame.Type, Convert.FromHexString(message));
        };
        return Task.FromResult(new OpenedTransport(Channel, TransportKind.Simulated, (ProtocolGeneration)generation, "Scripted"));
    }

    /// <summary>Opens the page and reads past the handshake, up to the first query of a feature.</summary>
    public async Task<DeviceViewModel> ConnectAsync()
    {
        var page = new DeviceViewModel(this, new DeviceServices(new AppSettings(), Dialogs, () => null), new DeviceConnectionOptions
        {
            OpenAttemptDelays = [TimeSpan.Zero],
            Session = new SessionOptions { Time = Clock, SettleDelay = TimeSpan.Zero },
        });
        page.Start();
        string[] handshake = generation == 2
            ? ["T1 0000", "T1 0600", "T2 0600", "T1 0401", "T1 0402", "T1 0403"]
            : ["T1 0000", "T1 0600", "T1 0401", "T1 0402", "T1 0403"];
        Assert.Equal(handshake, await NextAsync(handshake.Length));
        // The page ignores messages until it has the session; the cards are made in the same step.
        await Eventually.TrueAsync(() => page.ReportedModel is not null, "the page took over the session");
        return page;
    }

    /// <summary>The next messages the app sends.</summary>
    public async Task<string[]> NextAsync(int count)
    {
        var sent = new string[count];
        for (int i = 0; i < count; i++) sent[i] = Text(await Channel.NextFrameAsync());
        return sent;
    }

    public void Send(string message)
    {
        var m = CardBench.Message(message);
        Channel.Send(m.Table == ControlTable.Table1 ? FrameType.ControlTable1 : FrameType.ControlTable2, m.Payload);
    }

    private static string Text(Frame frame) => ProtocolMessage.FromFrame(frame)!.ToString();

    private static string List(int generation, string ids)
    {
        var codes = ids.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return $"0700{codes.Length:X2}" + string.Concat(codes.Select(c => generation == 2 ? c + "00" : c));
    }
}

/// <summary>Answers every question the same way, and keeps what was asked.</summary>
internal sealed class ScriptedDialogs : IDialogService
{
    /// <summary>"yes", "no", "left" or "right". A question that can't be answered so is cancelled.</summary>
    public string Answer { get; set; } = "yes";
    public List<string> Asked { get; } = [];

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Cancel", CancellationToken cancellationToken = default)
    {
        Asked.Add($"{title} [{confirmText}/{cancelText}]");
        return Task.FromResult(Answer == "yes");
    }

    public Task InformAsync(string title, string message, CancellationToken cancellationToken = default)
    {
        Asked.Add(title);
        return Task.CompletedTask;
    }

    public Task<int?> ChooseAsync(string title, string message, string first, string second, string cancelText = "Cancel", CancellationToken cancellationToken = default)
    {
        Asked.Add($"{title} [{first}/{second}]");
        return Task.FromResult<int?>(Answer switch { "left" => 0, "right" => 1, _ => null });
    }
}
