using OpenSSC.Services;

namespace OpenSSC.AppTests;

/// <summary>The autostart entry on Linux.</summary>
public sealed class StartupRegistrationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("openssc-autostart-").FullName;

    private string Entry => Path.Combine(_folder, "autostart", "openssc.desktop");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("/opt/openssc/OpenSSC", "\"/opt/openssc/OpenSSC\" --background")]
    [InlineData("/home/me/My apps/100%/OpenSSC", "\"/home/me/My apps/100%%/OpenSSC\" --background")]
    [InlineData("/odd/$a`b\"c\\d/OpenSSC", @"""/odd/\\$a\\`b\\""c\\\\d/OpenSSC"" --background")]
    public void Turns_on_and_off(string executable, string exec)
    {
        var startup = StartupRegistration.ForFile(executable, Entry);
        Assert.False(startup.IsEnabled);

        startup.Set(true);
        Assert.Contains($"Exec={exec}", File.ReadAllLines(Entry));
        Assert.Equal("[Desktop Entry]", File.ReadLines(Entry).First());
        Assert.True(startup.IsEnabled);
        Assert.False(StartupRegistration.ForFile(executable + "2", Entry).IsEnabled);

        startup.Set(false);
        Assert.False(File.Exists(Entry));
        Assert.False(startup.IsEnabled);
        startup.Set(false); // nothing left to remove
    }

    [Theory]
    [InlineData("Hidden=true")]
    [InlineData("X-GNOME-Autostart-enabled=false")]
    public void Is_off_when_the_desktop_turned_the_entry_off(string line)
    {
        var startup = StartupRegistration.ForFile("/opt/OpenSSC", Entry);
        startup.Set(true);
        File.AppendAllText(Entry, line + "\n");
        Assert.False(startup.IsEnabled);

        startup.Set(true);
        Assert.True(startup.IsEnabled);
    }
}
