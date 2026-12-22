using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.General;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>
/// The cards of one device, without the device: made by <see cref="FeatureCatalog"/> from a
/// capability list, on a <see cref="RecordingChannel"/> and a clock the test moves. Messages are
/// text: the table, then the payload in hexadecimal, such as "T1 F70101".
/// </summary>
internal sealed class CardBench
{
    public const string Address = "A4:C3:F0:85:1D:01";
    /// <summary><see cref="Address"/> as the 17 characters the device sends.</summary>
    public const string AddressHex = "41343A43333A46303A38353A31443A3031";

    /// <param name="capabilities">For example "T1 12 50, T2 32". Null when the device gave no list.</param>
    public CardBench(int generation, string? capabilities, string name = "Test device", byte? series = null, bool confirm = true)
    {
        // Without a UI thread to post to, a debounced write runs as soon as the clock passes its time.
        SynchronizationContext.SetSynchronizationContext(null);
        Dialogs = new FakeDialogs(confirm);
        Channel = new RecordingChannel((ProtocolGeneration)generation, Declare(capabilities), Clock);
        Context = new FeatureContext(Channel, new DeviceIdentity(null, null, series, null), ModelCatalog.Match(name), name,
            Dialogs, Notices.Add, "3C:22:FB:7E:42:10", Clock);
        Cards = FeatureCatalog.Create(Context, new AppSettings(), new DeviceDetails(null, null, null));
    }

    public ManualClock Clock { get; } = new();
    public FakeDialogs Dialogs { get; }
    public RecordingChannel Channel { get; }
    public FeatureContext Context { get; }
    public List<DeviceNotice> Notices { get; } = [];
    public IReadOnlyList<FeatureViewModel> Cards { get; }

    public T Card<T>() where T : FeatureViewModel => Cards.OfType<T>().Single();

    public static string[] Queries(FeatureViewModel card) =>
        card.InitialQueries().Select(q => new ProtocolMessage(q.Table, q.Payload).ToString()).ToArray();

    public static ProtocolMessage Message(string text) => new(
        text[..2] switch { "T1" => ControlTable.Table1, "T2" => ControlTable.Table2, _ => throw new FormatException(text) },
        Convert.FromHexString(text[2..].Replace(" ", "")));

    /// <summary>
    /// The device sends these, and every card gets them, as in the app. Showing what a device
    /// reports must never send anything back, so that is checked every time.
    /// </summary>
    public void Receive(params string[] messages)
    {
        Assert.Empty(Channel.Sent);
        foreach (var message in messages.Select(Message))
        {
            Channel.Deliver(message);
            foreach (var card in Cards) card.Receive(message);
        }
        Assert.Empty(Channel.Sent);
    }

    /// <summary>Checks what was sent since the last check, in order.</summary>
    public void AssertSent(params string[] messages) => Assert.Equal(messages.Select(m => Message(m).ToString()), Channel.TakeSent());

    /// <summary>Lets time pass, and checks that nothing was sent before the end of it.</summary>
    public void AssertSentAfter(int milliseconds, params string[] messages)
    {
        Clock.Advance(TimeSpan.FromMilliseconds(milliseconds - 1));
        Assert.Empty(Channel.Sent);
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        AssertSent(messages);
    }

    private static CapabilitySet Declare(string? capabilities) => capabilities is null
        ? CapabilitySet.Unknown
        : new CapabilitySet(
            from list in capabilities.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            let message = Message(list)
            from id in message.Payload
            select new Capability(message.Table, id, 0x00), isKnown: true);
}
