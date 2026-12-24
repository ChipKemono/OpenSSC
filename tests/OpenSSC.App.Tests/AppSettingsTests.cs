using System.Runtime.InteropServices;
using System.Text.Json;
using OpenSSC.Services;

namespace OpenSSC.AppTests;

/// <summary>The settings file: what is kept when it is old, damaged or being written. Uses its own temporary folder.</summary>
public sealed class AppSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("OpenSSC.Tests.").FullName;

    private string FilePath => Path.Combine(_folder, "settings.json");
    private string DamagedPath => FilePath + ".bad";

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Everything_that_was_changed_comes_back()
    {
        var settings = AppSettings.Load(FilePath);
        settings.ConnectionFlyouts = false;
        settings.ModeFlyouts = false;
        settings.BatteryFlyouts = false;
        settings.FastPairPopups = false;
        settings.LogProtocolTraffic = false;
        settings.Window = new WindowPlacement(-1200, 80, 1026.4, 718.4, Maximised: true);
        settings.RememberFastPairModel("0A1B2C", "WH-1000XM5");

        var again = AppSettings.Load(FilePath);

        Assert.False(again.ConnectionFlyouts);
        Assert.False(again.ModeFlyouts);
        Assert.False(again.BatteryFlyouts);
        Assert.False(again.FastPairPopups);
        Assert.False(again.LogProtocolTraffic);
        Assert.Equal(new WindowPlacement(-1200, 80, 1026.4, 718.4, Maximised: true), again.Window);
        Assert.Equal("WH-1000XM5", again.FastPairModels["0a1b2c"]);
        Assert.Equal(["settings.json"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{ "SomethingNewer": 5 }""")]
    public void Missing_settings_keep_their_defaults(string json)
    {
        File.WriteAllText(FilePath, json);

        var settings = AppSettings.Load(FilePath);

        Assert.True(settings.ConnectionFlyouts);
        Assert.True(settings.ModeFlyouts);
        Assert.True(settings.BatteryFlyouts);
        Assert.True(settings.FastPairPopups);
        Assert.True(settings.LogProtocolTraffic);
        Assert.Empty(settings.FastPairModels);
        Assert.Null(settings.Window);
    }

    [Fact]
    public void A_missing_setting_does_not_affect_the_others()
    {
        File.WriteAllText(FilePath, """{ "ModeFlyouts": false }""");

        var settings = AppSettings.Load(FilePath);

        Assert.False(settings.ModeFlyouts);
        Assert.True(settings.BatteryFlyouts);
    }

    [Theory]
    [InlineData("")]
    [InlineData("""{ "ConnectionFlyouts": fal""")]
    [InlineData("""{ "FastPairModels": 3 }""")]
    [InlineData("\0\0\0\0\0\0\0\0")]
    public void A_damaged_file_is_kept_under_another_name(string damaged)
    {
        File.WriteAllText(FilePath, damaged);

        var settings = AppSettings.Load(FilePath);
        Assert.True(settings.ConnectionFlyouts);
        settings.ModeFlyouts = false;
        settings.BatteryFlyouts = false;

        Assert.Equal(damaged, File.ReadAllText(DamagedPath));
        var again = AppSettings.Load(FilePath);
        Assert.False(again.ModeFlyouts);
        Assert.False(again.BatteryFlyouts);
    }

    /// <summary>
    /// A file another program holds open can't be read or renamed. Once it can, it is set aside like
    /// a damaged one, because its settings were never loaded.
    /// </summary>
    [Fact]
    public void A_locked_file_is_not_overwritten()
    {
        const string json = """{ "ConnectionFlyouts": false }""";
        File.WriteAllText(FilePath, json);
        AppSettings settings;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settings = AppSettings.Load(FilePath);
            settings.ModeFlyouts = false;
        }
        // Linux lets a locked file be moved, so there it has been set aside by now.
        Assert.Equal(json, File.ReadAllText(OperatingSystem.IsWindows() ? FilePath : DamagedPath));

        settings.BatteryFlyouts = false;

        Assert.Equal(json, File.ReadAllText(DamagedPath));
        Assert.False(AppSettings.Load(FilePath).ModeFlyouts);
    }

    /// <summary>
    /// A second name for the old file shows whether it was written to: a save that is interrupted
    /// must leave either the old settings or the new ones, never half a file.
    /// </summary>
    [Fact]
    public void Saving_replaces_the_file_instead_of_writing_into_it()
    {
        AppSettings.Load(FilePath).ModeFlyouts = false;
        string before = File.ReadAllText(FilePath);
        string oldFile = Path.Combine(_folder, "old");
        CreateHardLink(oldFile, FilePath);

        AppSettings.Load(FilePath).BatteryFlyouts = false;

        Assert.Equal(before, File.ReadAllText(oldFile));
        Assert.False(AppSettings.Load(FilePath).BatteryFlyouts);
    }

    [Fact]
    public void The_file_has_the_format_of_earlier_versions()
    {
        AppSettings.Load(FilePath).RememberFastPairModel("0A1B2C", "WH-1000XM5");

        using var json = JsonDocument.Parse(File.ReadAllText(FilePath));
        foreach (var name in new[] { "ConnectionFlyouts", "ModeFlyouts", "BatteryFlyouts", "FastPairPopups", "LogProtocolTraffic" })
            Assert.Equal(JsonValueKind.True, json.RootElement.GetProperty(name).ValueKind);
        Assert.Equal("WH-1000XM5", json.RootElement.GetProperty("FastPairModels").GetProperty("0A1B2C").GetString());
    }

#if LINUX
    private static void CreateHardLink(string newName, string existing) => Assert.Equal(0, Link(existing, newName));

    [DllImport("libc", EntryPoint = "link", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern int Link(string existing, string newName);
#else
    private static void CreateHardLink(string newName, string existing) => Assert.True(CreateHardLink(newName, existing, 0));

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newName, string existing, nint reserved);
#endif
}
