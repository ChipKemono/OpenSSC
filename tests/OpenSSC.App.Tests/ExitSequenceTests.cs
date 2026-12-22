using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC.AppTests;

/// <summary>OpenSSC always ends when it is told to, whatever the Bluetooth calls do.</summary>
[Collection("Headless UI")]
public class ExitSequenceTests
{
    private static readonly Task Never = new TaskCompletionSource().Task;

    private readonly ManualClock _clock = new();
    private int _shutDowns;
    private int _processEnds;
    private int? _exitCode;

    private ExitSequence Create(Func<Task> release) =>
        new(release, exitCode => { _shutDowns++; _exitCode = exitCode; }, _ => Interlocked.Increment(ref _processEnds), _clock);

    [Fact]
    public async Task Lets_go_of_the_devices_before_shutting_down()
    {
        var released = new TaskCompletionSource();
        var exit = Create(() => released.Task);

        var running = exit.RunAsync();
        Assert.True(exit.HasStarted);
        Assert.Equal(0, _shutDowns);

        released.SetResult();
        await running;
        Assert.Equal(1, _shutDowns);
        Assert.Equal(0, _exitCode);
        Assert.Equal(0, _processEnds);
    }

    [Fact]
    public async Task Shuts_down_when_letting_go_fails()
    {
        await Create(() => throw new InvalidOperationException("The Bluetooth radio is gone")).RunAsync();
        Assert.Equal(1, _shutDowns);

        await Create(() => Task.FromException(new InvalidOperationException("The Bluetooth radio is gone"))).RunAsync();
        Assert.Equal(2, _shutDowns);
    }

    [Fact]
    public async Task Shuts_down_when_letting_go_takes_too_long()
    {
        var running = Create(() => Never).RunAsync();
        await _clock.PassAsync(ExitSequence.ReleaseTime);

        await running.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(1, _shutDowns);
    }

    [Fact]
    public async Task Ends_the_process_when_a_call_never_returns()
    {
        using var stuck = new ManualResetEventSlim();
        var running = Task.Run(() => Create(() =>
        {
            stuck.Wait();
            return Task.CompletedTask;
        }).RunAsync(), TestContext.Current.CancellationToken);

        await _clock.PassAsync(ExitSequence.LastResort);
        Assert.Equal(1, _processEnds);
        Assert.Equal(0, _shutDowns);

        stuck.Set();
        await running;
    }

    [Fact]
    public async Task Exiting_twice_does_it_once()
    {
        int releases = 0;
        var exit = Create(() => { releases++; return Task.CompletedTask; });

        await exit.RunAsync();
        await exit.RunAsync();
        exit.ReleaseNow(); // the shutdown itself reports that the app is exiting

        Assert.Equal(1, releases);
        Assert.Equal(1, _shutDowns);
    }

    [Fact]
    public async Task Signing_out_does_not_wait_long_for_the_devices()
    {
        var signingOut = Task.Run(Create(() => Never).ReleaseNow, TestContext.Current.CancellationToken);
        await _clock.PassAsync(ExitSequence.SignOutReleaseTime);

        await signingOut.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(0, _shutDowns); // Avalonia is already doing that
    }

    [Fact]
    public async Task An_error_nobody_caught_ends_OpenSSC_in_an_orderly_way()
    {
        int releases = 0;
        var exit = Create(() => { releases++; return Task.CompletedTask; });
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(() =>
        {
            Dispatcher.UIThread.UnhandledException += exit.OnUnhandledException;
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("A click handler failed"));
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("And so did the next one"));
            Dispatcher.UIThread.RunJobs();
        }, TestContext.Current.CancellationToken);

        Assert.Equal(1, releases);
        Assert.Equal(1, _shutDowns);
        Assert.Equal(ExitSequence.ErrorExitCode, _exitCode);

        // Nothing ends the process under the message that Program shows then.
        await _clock.IdleAsync();
    }

    /// <summary>The UI thread is blocked at that moment, so this fails if letting go needs it.</summary>
    [Fact]
    public async Task Signing_out_lets_go_of_the_devices()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        var (connected, left, finished) = await session.Dispatch(async () =>
        {
            var registry = new DeviceRegistry(new AppSettings(), new FakeDialogs(), demo: true);
            await registry.StartAsync();
            await TestSupport.WaitUntil(() => registry.Devices.Count(d => d.IsConnected && !d.IsLoadingFeatures) >= 5, seconds: 20);
            var devices = registry.Devices.ToList();
            var page = new Window
            {
                Content = new DevicePageView { DataContext = devices.First(d => d.IsConnected) },
                Width = 900, Height = 700,
            };
            page.Show();
            page.Close();
            int before = devices.Count(d => d.IsConnected);

            bool finished = false;
            new ExitSequence(async () =>
            {
                await registry.DisposeAsync();
                finished = true;
            }, _ => { }, _ => { }).ReleaseNow();

            return (before, devices.Count(d => d.IsConnected), finished);
        }, TestContext.Current.CancellationToken);

        Assert.True(connected >= 5);
        Assert.Equal(0, left);
        Assert.True(finished);
    }
}
