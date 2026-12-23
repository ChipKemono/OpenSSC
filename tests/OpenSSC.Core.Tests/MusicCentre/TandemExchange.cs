using OpenSSC.Core.MusicCentre;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Takes one setting through description, query, reply and change, once as a sound setting (messages
/// 06, 91 to 93, with a control number) and once as a system setting (0C, F2 to F4, without). Its
/// item is 0007; a list is addressed by its choice instead.
/// </summary>
internal static class TandemExchange
{
    /// <param name="element">Select type, detail and choices, as in the description.</param>
    /// <param name="range">Minimum, maximum and step the control should have.</param>
    /// <param name="reply">What the device says: item, then value type, length and value.</param>
    /// <param name="value">What the control should then show.</param>
    /// <param name="write">The value to write.</param>
    /// <param name="set">What should be sent for it: item, then value type, length and value.</param>
    public static async Task RunAsync(string element, ControlKind kind, string range, (string Item, string Data) reply, double? value,
        double write, (string Item, string Data) set)
    {
        await RunAsync(
            ["06 20 05 01 FFFF 01 0007 'Setting'", "06 20 05 02 0007" + element], "912005000700",
            $"92 20 05 {reply.Item} 00 00 00 {reply.Data}", $"932005{set.Item}{set.Data}");
        await RunAsync(
            ["0C 10 01 FFFF 01 0007 'Setting'", "0C 10 02 0007" + element], "F2100007",
            $"F3 10 {reply.Item} 00 00 {reply.Data}", $"F410{set.Item}{set.Data}");

        async Task RunAsync(string[] description, string query, string answer, string expected)
        {
            await using var rig = await Rig.ReadyTandemAsync(description);
            var control = rig.Control("Setting");
            Assert.Equal((kind, range), (control.Kind, Wire.Range(control.Minimum, control.Maximum, control.Step)));

            rig.On(query, answer);
            await rig.RefreshAsync();
            Assert.Equal([query], rig.TakeSent());
            Assert.Equal(value, rig.State("Setting").Value);
            Assert.True(rig.State("Setting").IsEnabled);

            // The setting is read back, so its state is what the device kept.
            Assert.True(await rig.WriteAsync("Setting", write));
            Assert.Equal([expected, query], rig.TakeSent());
            Assert.Equal(value, rig.State("Setting").Value);
        }
    }
}
