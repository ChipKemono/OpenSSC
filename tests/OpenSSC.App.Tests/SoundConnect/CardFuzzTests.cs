using OpenSSC.Core.Diagnostics;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>Whatever a device sends, a card may neither fail nor send anything back. Seeds are fixed, so a failure repeats.</summary>
public class CardFuzzTests
{
    private sealed class Errors(string deviceName) : ILogSink
    {
        public List<string> Lines { get; } = [];

        public void Write(DateTime time, LogLevel level, string message)
        {
            // Other tests log at the same time; only this device's lines count.
            if (level == LogLevel.Error && message.Contains(deviceName)) lock (Lines) Lines.Add(message);
        }
    }

    private static readonly string EveryId = Convert.ToHexString(Enumerable.Range(0, 256).Select(i => (byte)i).ToArray());

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void RandomMessages_NeitherFailNorSendAnything(int generation, bool declaresEverything)
    {
        string name = $"Fuzz {generation} {declaresEverything}";
        var random = new Random(generation);
        var bench = new CardBench(generation, declaresEverything ? $"T1 {EveryId}, T2 {EveryId}" : null, name);
        // Real sub-functions, so that messages get past the first check: those the cards ask about.
        var subs = bench.Cards.SelectMany(CardBench.Queries).Select(q => q[5..7]).Distinct().ToArray();
        var errors = new Errors(name);
        Log.AddSink(errors);
        try
        {
            for (int i = 0; i < 3000; i++)
            {
                // Replies and notifications have odd IDs.
                string message = $"T{random.Next(1, 3)} {random.Next(1, 16):X}{random.Next(0, 7) * 2 + 1:X}{subs[random.Next(subs.Length)]}";
                for (int length = random.Next(0, 12); length > 0; length--) message += $"{(random.Next(2) == 0 ? random.Next(4) : random.Next(256)):X2}";
                bench.Receive(message);
            }
            bench.Clock.Advance(TimeSpan.FromSeconds(5));
            bench.AssertSent();
        }
        finally { Log.RemoveSink(errors); }
        Assert.Empty(errors.Lines);
    }
}
