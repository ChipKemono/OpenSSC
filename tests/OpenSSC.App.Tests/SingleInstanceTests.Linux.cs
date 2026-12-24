using OpenSSC.Services;

namespace OpenSSC.AppTests;

public sealed class SingleInstanceTests : IDisposable
{
    private static readonly StartupOptions Real = StartupOptions.Parse([]), Demo = StartupOptions.Parse(["--demo"]);

    private readonly string _folder = Directory.CreateTempSubdirectory("openssc-instance-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_second_launch_shows_the_first()
    {
        int shown = 0;
        using var first = SingleInstance.Claim(Real, _folder);
        Assert.NotNull(first);
        first.Listen(() => Interlocked.Increment(ref shown));

        for (int launch = 1; launch <= 2; launch++)
        {
            Assert.Null(SingleInstance.Claim(Real, _folder));
            await TestSupport.WaitUntil(() => Volatile.Read(ref shown) == launch);
        }

        using var demo = SingleInstance.Claim(Demo, _folder);
        Assert.NotNull(demo); // the demo runs next to the real one
    }

    [Fact]
    public async Task Starts_after_the_first_ended_or_was_killed()
    {
        var first = SingleInstance.Claim(Real, _folder)!;
        first.Listen(() => { });
        first.Dispose();
        File.WriteAllText(Path.Combine(_folder, "openssc.sock"), ""); // a killed process leaves its socket

        int shown = 0;
        using var next = SingleInstance.Claim(Real, _folder);
        Assert.NotNull(next);
        next.Listen(() => Interlocked.Increment(ref shown));
        Assert.Null(SingleInstance.Claim(Real, _folder));
        await TestSupport.WaitUntil(() => Volatile.Read(ref shown) == 1);
    }
}
