namespace OpenSSC.AppTests;

public class StartupOptionsTests
{
    [Theory]
    [InlineData(new string[0], false, false)]
    [InlineData(new[] { "--background" }, true, false)]
    [InlineData(new[] { "--Demo", "--BACKGROUND" }, true, true)]
    [InlineData(new[] { "demo", "--other" }, false, false)]
    public void Reads_the_command_line(string[] args, bool background, bool demo) =>
        Assert.Equal(new StartupOptions(background, demo), StartupOptions.Parse(args));

    /// <summary>An event wakes only one waiting process, so a shared one could show the demo instead of the real window.</summary>
    [Fact]
    public void Demo_mode_and_the_real_app_do_not_signal_each_other()
    {
        var real = StartupOptions.Parse([]);
        var demo = StartupOptions.Parse(["--demo"]);

        Assert.NotEqual(real.MutexName, demo.MutexName);
        Assert.NotEqual(real.ShowEventName, demo.ShowEventName);
        Assert.Equal(real.ShowEventName, StartupOptions.Parse(["--background"]).ShowEventName);

        // Names that earlier versions use too, so that during an update the old and the new one see each other.
        Assert.Equal(@"Local\OpenSSC.SingleInstance", real.MutexName);
        Assert.Equal(@"Local\OpenSSC.ShowMainWindow", real.ShowEventName);
    }
}
