using System.Globalization;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Mc1;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Settings over MC1: M10 to M12 of docs/audit/PROTOCOLS.md, from "MC1, Settings" in
/// docs/MUSIC-CENTRE-PROTOCOL.md. That page gives the start of a status and the values; what follows
/// the start of a status is in <see cref="Mc1CharacterisationTests"/>.
/// </summary>
public class Mc1SettingsTests
{
    /// <summary>A device with one setting, number 0012.</summary>
    /// <param name="status">The status after the setting's number: name type, name, availability, question first, and the rest.</param>
    /// <param name="flags">More members of its node in the tree, such as <c>, "set": false</c>.</param>
    internal static Rig<Mc1Session> WithSetting(string type, string function, string status, string flags = "") =>
        Rig.Mc1("30")
            .WithTree($$"""{ "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [ { "id": 18, "type": "{{type}}", "txt": "r:From the tree"{{flags}} } ] } }""")
            .On($"32{function}0012", $"33 {function} 0012 {status}");

    // ------------------------------------------------------------------ values

    /// <summary>On/off is 00 for on; a list has the choice's index; ranges have four bytes.</summary>
    [Theory]
    [InlineData("b", "32", "", ControlKind.Toggle, "36320012", "37 32 0012 00", 1, 0, "3832001201")]
    [InlineData("b", "32", "", ControlKind.Toggle, "36320012", "37 32 0012 01", 0, 1, "3832001200")]
    [InlineData("es", "33", "02 000000 01 'A' 000000 01 'B'", ControlKind.Choice, "36330012", "37 33 0012 01", 1, 0, "3833001200")]
    [InlineData("ei", "34", "02 000000 0000000F 000000 0000001E", ControlKind.Choice, "36340012", "37 34 0012 00", 0, 1, "3834001201")]
    [InlineData("ef", "35", "02 000000 3FC00000 000000 40000000", ControlKind.Choice, "36350012", "37 35 0012 01", 1, 1, "3835001201")]
    [InlineData("ri", "36", "00 FFFFFFF6 0000000A 01", ControlKind.Number, "36360012", "37 36 0012 FFFFFFFC", -4, 6, "3836001200000006")]
    [InlineData("ri", "36", "00 FFFFFFF6 0000000A 01", ControlKind.Number, "36360012", "37 36 0012 0000000A", 10, -99, "38360012FFFFFFF6")]
    [InlineData("rf", "37", "00 BF800000 3F800000", ControlKind.Number, "36370012", "37 37 0012 3E99999A", 0.3, -0.5, "38370012BF000000")]
    [InlineData("rf", "37", "00 BF800000 3F800000", ControlKind.Number, "36370012", "37 37 0012 BF800000", -1, 7, "383700123F800000")]
    public async Task AValue_IsAskedSetAndFollowed(string type, string function, string rest, ControlKind kind, string query, string reply,
        double value, double write, string set)
    {
        await using var rig = await WithSetting(type, function, "01 'Setting' 00 00" + rest).On(query, reply).ReadyAsync();
        Assert.Equal((kind, ControlArea.Sound, "Sound"), (rig.Control("Setting").Kind, rig.Control("Setting").Area, rig.Control("Setting").Group));

        await rig.RefreshAsync();
        Assert.Equal([query], rig.TakeSent());
        Assert.Equal(value, rig.State("Setting").Value);

        // Read back, so its state is what the device kept.
        Assert.True(await rig.WriteAsync("Setting", write));
        Assert.Equal([set, query], rig.TakeSent());
        Assert.Equal(value, rig.State("Setting").Value);

        // 39 announces a value in the same layout.
        await rig.ReceiveAsync("39" + set[2..]);
        double announced = kind == ControlKind.Number ? Math.Clamp(write, rig.Control("Setting").Minimum, rig.Control("Setting").Maximum) : write;
        Assert.Equal(announced, rig.State("Setting").Value);
    }

    /// <summary>A text has a text type before it: 1 for the text itself.</summary>
    [Theory]
    [InlineData("Kitchen", "3831001201" + "07" + "4B69746368656E")]
    [InlineData("Café", "3831001201" + "05" + "436166C3A9")]
    [InlineData("", "3831001201" + "00")]
    [InlineData("Dining room", "3831001201" + "08" + "44696E696E672072")] // cut to the eight bytes it may have
    [InlineData("Salle à", "3831001201" + "08" + "53616C6C6520C3A0")]
    [InlineData("Badezim\u00e4", "3831001201" + "07" + "426164657A696D")] // no half characters
    public async Task AText_IsWrittenAsUtf8(string text, string set)
    {
        await using var rig = await WithSetting("s", "31", "01 'Name' 00 00 00 00 08").On("36310012", "37 31 0012 01 'Büro'").ReadyAsync();
        Assert.Equal((ControlKind.Text, 8), (rig.Control("Name").Kind, rig.Control("Name").MaximumLength));
        Assert.True(await rig.WriteAsync("Name", new ControlWrite { Text = text }));
        Assert.Equal([set, "36310012"], rig.TakeSent());
        Assert.Equal((null, "Büro"), (rig.State("Name").Value, rig.State("Name").Text));
    }

    [Fact]
    public async Task AnAction_IsConfirmedAndSentWithoutAValue()
    {
        await using var rig = await WithSetting("xc", "39", "01 'Reset' 00 00").ReadyAsync();
        Assert.Equal((ControlKind.Action, true), (rig.Control("Reset").Kind, rig.Control("Reset").NeedsConfirmation));
        await rig.RefreshAsync();
        Assert.True(await rig.WriteAsync("Reset", 0));
        Assert.Equal(["38390012"], rig.TakeSent());
        await rig.ReceiveAsync("39 39 0012 00"); // its result
        Assert.Null(rig.State("Reset").Value);
    }

    /// <summary>Settings the tree says can't be set are shown as text.</summary>
    [Theory]
    [InlineData("b", "32", "", "37 32 0012 00", "On")]
    [InlineData("b", "32", "", "37 32 0012 01", "Off")]
    [InlineData("es", "33", "02 000000 01 'A' 000000 01 'B'", "37 33 0012 01", "B")]
    [InlineData("es", "33", "02 000000 01 'A' 000000 01 'B'", "37 33 0012 05", null)]
    [InlineData("ei", "34", "01 000000 0000001E", "37 34 0012 00", "30")]
    [InlineData("ri", "36", "00 00000000 00000064 01", "37 36 0012 0000002A", "42")]
    [InlineData("s", "31", "00 00 20", "37 31 0012 01 '1234567'", "1234567")]
    public async Task AReadOnlySetting_IsShownAndNotWritten(string type, string function, string rest, string reply, string? text)
    {
        await using var rig = await WithSetting(type, function, "01 'Setting' 00 00" + rest, """, "set": false""")
            .On($"36{function}0012", reply).ReadyAsync();
        Assert.Equal(ControlKind.Label, rig.Control("Setting").Kind);
        await rig.RefreshAsync();
        Assert.Equal(text, rig.State("Setting").Text);

        rig.TakeSent();
        Assert.False(await rig.WriteAsync("Setting", new ControlWrite { Value = 1, Text = "x" }));
        Assert.Empty(rig.TakeSent());
    }

    [Fact]
    public async Task AWriteOnlySetting_IsNeverAskedFor()
    {
        await using var rig = await WithSetting("b", "32", "01 'Setting' 00 00", """, "get": false""").ReadyAsync();
        await rig.RefreshAsync();
        Assert.True(await rig.WriteAsync("Setting", 1));
        Assert.Equal(["3832001200"], rig.TakeSent());
    }

    [Theory]
    [InlineData("37 32 0013 00")] // another setting
    [InlineData("37 36 0012 00000000")] // another function
    public async Task AValueForSomethingElse_IsIgnored(string message)
    {
        await using var rig = await WithSetting("b", "32", "01 'Setting' 00 00").ReadyAsync();
        await rig.ReceiveAsync(message);
        Assert.Null(rig.State("Setting").Value);
    }

    // ------------------------------------------------------------------ status

    /// <summary>Text type, name, 00 for available, and whether to ask first.</summary>
    [Theory]
    [InlineData("01 'Setting' 00 00", true, false)]
    [InlineData("01 'Setting' 01 00", false, false)]
    [InlineData("01 'Setting' 00 01", true, true)]
    public async Task AStatus_SaysWhetherASettingCanBeUsed(string status, bool enabled, bool asksFirst)
    {
        await using var rig = await WithSetting("b", "32", status).ReadyAsync();
        Assert.Equal((enabled, asksFirst), (rig.State("Setting").IsEnabled, rig.Control("Setting").NeedsConfirmation));
    }

    [Theory]
    [InlineData("b", "32", "")]
    [InlineData("s", "31", "00 00 20")]
    [InlineData("es", "33", "02 000000 01 'A' 000000 01 'B'")]
    [InlineData("ei", "34", "02 000000 0000000F 000000 0000001E")]
    [InlineData("ef", "35", "02 000000 3FC00000 000000 40000000")]
    [InlineData("ri", "36", "00 FFFFFFF6 0000000A 01")]
    [InlineData("rf", "37", "00 BF800000 3F800000")]
    [InlineData("xc", "39", "")]
    public async Task ANewStatus_ChangesTheNameAndAvailability(string type, string function, string rest)
    {
        await using var rig = await WithSetting(type, function, "01 'Before' 00 00" + rest).ReadyAsync();
        string key = rig.Control("Before").Key;
        await rig.ReceiveAsync($"35 {function} 0012 01 'After' 01 00 {rest}");
        Assert.Equal((key, false), (rig.Control("After").Key, rig.State("After").IsEnabled));

        await rig.ReceiveAsync($"33 {function} 0012 01 'After' 00 00 {rest}");
        Assert.True(rig.State("After").IsEnabled);
        Assert.Empty(rig.TakeSent());
    }

    [Fact]
    public async Task ANewStatus_ChangesTheRangeAndKeepsTheValue()
    {
        await using var rig = await WithSetting("ri", "36", "01 'Bass' 00 00 00 FFFFFFF6 0000000A 01").ReadyAsync();
        await rig.ReceiveAsync("37 36 0012 00000003");
        await rig.ReceiveAsync("35 36 0012 01 'Bass' 00 00 00 00000000 00000005 01");
        Assert.Equal((0, 5), (rig.Control("Bass").Minimum, rig.Control("Bass").Maximum));
        Assert.Equal(3, rig.State("Bass").Value);
    }

    [Fact]
    public async Task ANewStatus_ChangesTheChoices()
    {
        await using var rig = await WithSetting("es", "33", "01 'Mode' 00 00 01 000000 01 'A'").ReadyAsync();
        await rig.ReceiveAsync("35 33 0012 01 'Mode' 00 00 02 000000 01 'B' 010000 01 'C'");
        Assert.Equal([(0, "B"), (1, "C")], rig.Control("Mode").Options.Select(o => (o.Id, o.Label)));
        Assert.Equal([1], rig.State("Mode").DisabledOptions);
    }

    [Theory]
    [InlineData("35 32 0013 01 'Other' 01 00")]
    [InlineData("35 39 0012 01 'Other' 01 00")]
    public async Task AStatusForSomethingElse_IsIgnored(string message)
    {
        await using var rig = await WithSetting("b", "32", "01 'Setting' 00 00").ReadyAsync();
        await rig.ReceiveAsync(message);
        Assert.Equal(["Sound / Setting"], rig.Listing);
        Assert.True(rig.State("Setting").IsEnabled);
    }

    /// <summary>One setting that can't be described doesn't cost the others.</summary>
    [Fact]
    public async Task Settings_AreAskedForInTheTreesOrder()
    {
        await using var rig = Rig.Mc1("30").WithTree("""
            { "a": { "id": 1, "type": "system", "txt": "r:System", "c": [
                { "id": 9, "type": "b", "txt": "r:Third" },
                { "id": 3, "type": "ri", "txt": "r:First" },
                { "id": 5, "type": "b", "txt": "r:Second" } ] } }
            """)
            .On("32360003", "33 36 0003 01 'First' 00 00 00 00000005 00000005 01") // a range of one number
            .On("32320005", "33 32 0005 01 'Second' 00 00")
            .On("32320009", "33 32 0009 01 'Third' 00 00");
        await rig.InitializeAsync();
        Assert.Equal(["3030", "32360003", "32320005", "32320009"], rig.Sent.TakeLast(4));
        Assert.Equal(["System / Second", "System / Third"], rig.Listing);
    }

    // ------------------------------------------------------------------ an archive that can't be read

    public static TheoryData<string, byte[]> BadArchives => new()
    {
        { "no bytes", [] },
        { "not an archive", [0xDE, 0xAD, 0xBE, 0xEF] },
        { "half an archive", Wire.Zip("{}")[..40] },
        { "an archive of something else", Wire.Zip("{}", "readme.txt") },
        { "broken JSON", Wire.Zip("""{ "a": { "id": 1, """) },
        { "no JSON", Wire.Zip("") },
        { "too much JSON", Wire.Zip(new string(' ', 4 * 1024 * 1024 + 1)) },
        { "a node whose ID is a text", Wire.Zip("""{ "a": { "id": "1", "type": "b" } }""") },
    };

    [Theory]
    [MemberData(nameof(BadArchives))]
    public async Task ABadArchive_CostsOnlyTheSettings(string what, byte[] archive)
    {
        await using var rig = await Rig.Mc1("30 D0").WithArchive(archive).ReadyAsync();
        Assert.True(rig.Listing.SequenceEqual(["Volume / Volume"]), what);
        await rig.RefreshAsync();
        Assert.Equal(12, rig.State("Volume").Value);
    }

    [Fact]
    public async Task ATextOfANumber_FollowsTheComputersLanguage()
    {
        await using var rig = await WithSetting("rf", "37", "01 'Gain' 00 00 00 BF800000 3F800000", """, "set": false""")
            .On("36370012", "37 37 0012 3F000000").ReadyAsync();
        await rig.RefreshAsync();
        Assert.Equal(0.5.ToString(CultureInfo.CurrentCulture), rig.State("Gain").Text);
    }
}
