using System.Text.Json;
using OpenSSC.Core.MusicCentre.Mc1;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>The settings tree: the archive and <c>settings_tree.json</c>, from "MC1, Settings" in docs/MUSIC-CENTRE-PROTOCOL.md.</summary>
public class Mc1SettingTreeTests
{
    /// <summary>Number, function, area, menu and title of every setting, and what it can't do.</summary>
    private static string[] Parse(string json) => Mc1SettingTree.Parse(Wire.Zip(json))
        .Select(s => $"{s.Id:X4} {s.Function:X2} {s.Area}: {s.Group} / {s.Title}{(s.CanRead ? "" : ", no get")}{(s.CanWrite ? "" : ", no set")}").ToArray();

    public static TheoryData<string, string, string[]> Trees => new()
    {
        {
            "every type of setting",
            """
            { "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [
                { "id": 1, "type": "s", "txt": "r:s" }, { "id": 2, "type": "b", "txt": "r:b" }, { "id": 3, "type": "es", "txt": "r:es" },
                { "id": 4, "type": "ei", "txt": "r:ei" }, { "id": 5, "type": "ef", "txt": "r:ef" }, { "id": 6, "type": "ri", "txt": "r:ri" },
                { "id": 7, "type": "rf", "txt": "r:rf" }, { "id": 8, "type": "xc", "txt": "r:xc" } ] } }
            """,
            [
                "0001 31 Sound: Sound / s", "0002 32 Sound: Sound / b", "0003 33 Sound: Sound / es", "0004 34 Sound: Sound / ei",
                "0005 35 Sound: Sound / ef", "0006 36 Sound: Sound / ri", "0007 37 Sound: Sound / rf", "0008 39 Sound: Sound / xc",
            ]
        },
        {
            "every type of menu",
            """
            {
              "a": { "id": 1, "type": "sound", "txt": "r:A", "c": [ { "id": 11, "type": "b", "txt": "r:a" } ] },
              "b": { "id": 2, "type": "system", "txt": "r:B", "c": [ { "id": 12, "type": "b", "txt": "r:b" } ] },
              "c": { "id": 3, "type": "power", "txt": "r:C", "c": [ { "id": 13, "type": "b", "txt": "r:c" } ] },
              "d": { "id": 4, "type": "other", "txt": "r:D", "c": [ { "id": 14, "type": "b", "txt": "r:d" } ] }
            }
            """,
            ["000B 32 Sound: A / a", "000C 32 System: B / b", "000D 32 Power: C / c", "000E 32 System: D / d"]
        },
        {
            "menus within menus belong where the outer one does",
            """
            { "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [
                { "id": 2, "type": "dir", "txt": "r:Folder", "c": [ { "id": 3, "type": "eq-w-pre", "txt": "r:Bands", "c": [ { "id": 4, "type": "ri", "txt": "r:Bass" } ] } ] },
                { "id": 5, "type": "b", "txt": "r:Boost" } ] } }
            """,
            ["0004 36 Sound: Bands / Bass", "0005 32 Sound: Sound / Boost"]
        },
        {
            "children are in ID order, at every level",
            """
            { "z": { "id": 9, "type": "b", "txt": "r:last" }, "a": { "id": 2, "type": "dir", "txt": "r:M", "c": [
                { "id": 8, "type": "b", "txt": "r:second" }, { "id": 7, "type": "b", "txt": "r:first" } ] } }
            """,
            ["0007 32 System: M / first", "0008 32 System: M / second", "0009 32 System: Settings / last"]
        },
        {
            "names are texts or IDs of texts",
            """
            { "a": { "id": 1, "type": "b", "txt": "e:NIGHT_MODE" }, "b": { "id": 2, "type": "b", "txt": "r:NIGHT_MODE" },
              "c": { "id": 3, "type": "b", "txt": "Night" }, "d": { "id": 4, "type": "b" }, "e": { "id": 5, "type": "b", "txt": 7 } }
            """,
            [
                "0001 32 System: Settings / Night mode", "0002 32 System: Settings / NIGHT_MODE", "0003 32 System: Settings / Other settings",
                "0004 32 System: Settings / Other settings", "0005 32 System: Settings / Other settings",
            ]
        },
        {
            "menus without a name",
            """
            { "a": { "id": 1, "type": "sound", "c": [ { "id": 11, "type": "b", "txt": "r:x" }, { "id": 12, "type": "eq-w-pre", "c": [ { "id": 13, "type": "b", "txt": "r:x" } ] } ] },
              "b": { "id": 2, "type": "power", "c": [ { "id": 14, "type": "b", "txt": "r:x" } ] }, "c": { "id": 3, "type": "system", "c": [ { "id": 15, "type": "b", "txt": "r:x" } ] } }
            """,
            ["000B 32 Sound: Sound / x", "000D 32 Sound: Equaliser / x", "000E 32 Power: Power / x", "000F 32 System: System / x"]
        },
        {
            "get and set",
            """
            { "a": { "id": 1, "type": "b", "txt": "r:x", "get": false }, "b": { "id": 2, "type": "b", "txt": "r:x", "set": false },
              "c": { "id": 3, "type": "b", "txt": "r:x", "get": true, "set": true } }
            """,
            ["0001 32 System: Settings / x, no get", "0002 32 System: Settings / x, no set", "0003 32 System: Settings / x"]
        },
        {
            "what can't be used is skipped",
            """
            { "a": { "id": 1, "type": "web-link", "txt": "r:Help" }, "b": { "id": 2 }, "c": { "type": "b", "txt": "r:No ID" }, "d": { "id": 65536, "type": "b" },
              "e": { "id": -1, "type": "b" }, "f": { "id": 1.5, "type": "b" }, "g": { "id": 3, "type": "dir" }, "h": { "id": 4, "type": "dir", "c": 5 },
              "i": 6, "j": { "id": 5, "type": 7 }, "k": { "id": 65535, "type": "b", "txt": "r:Highest" }, "l": { "id": 0, "type": "b", "txt": "r:Lowest" },
              "m": { "id": 6, "type": "dir", "txt": "r:M", "c": [ 1, null, "x", [], { "id": 7, "type": "b", "txt": "r:Only" } ] } }
            """,
            ["0000 32 System: Settings / Lowest", "0007 32 System: M / Only", "FFFF 32 System: Settings / Highest"]
        },
        { "nothing", "{}", [] },
        { "not an object", """[ { "id": 1, "type": "b" } ]""", [] },
    };

    [Theory]
    [MemberData(nameof(Trees))]
    public void ATree_HoldsTheseSettings(string what, string json, string[] expected)
    {
        var settings = Parse(json);
        Assert.True(expected.SequenceEqual(settings), $"{what}: {string.Join("; ", settings)}");
    }

    [Theory]
    [InlineData("settings_tree.json")]
    [InlineData("SETTINGS_TREE.JSON")]
    [InlineData("some/folder/settings_tree.json")]
    public void TheFile_IsFoundByName(string entry) =>
        Assert.Single(Mc1SettingTree.Parse(Wire.Zip("""{ "a": { "id": 1, "type": "b" } }""", entry)));

    /// <summary>Four megabytes: the limit, and one byte over it.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void ATree_HasALargestSize(int over, bool readable)
    {
        const string json = """{ "a": { "id": 1, "type": "b" } }""";
        byte[] archive = Wire.Zip(json + new string(' ', 4 * 1024 * 1024 - json.Length + over));
        if (readable) Assert.Single(Mc1SettingTree.Parse(archive));
        else Assert.Throws<InvalidDataException>(() => Mc1SettingTree.Parse(archive));
    }

    /// <summary>However an archive is damaged, the session knows the exception.</summary>
    [Fact]
    public void ADamagedArchive_IsReadOrRefused()
    {
        byte[] archive = Wire.Zip("""{ "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [ { "id": 18, "type": "b" }, { "id": 19, "type": "es" } ] } }""");
        for (int length = 0; length < archive.Length; length++) Try(archive[..length]);
        for (int at = 0; at < archive.Length; at++)
            foreach (byte change in new byte[] { 0x01, 0x10, 0x80, 0xFF })
            {
                byte[] damaged = [.. archive];
                damaged[at] ^= change;
                Try(damaged);
            }

        static void Try(byte[] bytes)
        {
            try { Mc1SettingTree.Parse(bytes); }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException) { }
        }
    }
}
