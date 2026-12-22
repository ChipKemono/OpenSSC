using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSSC.Flyouts;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC.AppTests;

/// <summary>
/// What happens to the windows when the user closes them, and when Windows signs out. These use a
/// plain window with the main window's handler, because headless mode can't open two FAAppWindows.
/// </summary>
[Collection("Headless UI")]
public class WindowClosingTests
{
    private static readonly DeviceNotice Notice = new(NoticeKind.LowBattery, Glyphs.Speaker, Text: "Low battery");

    [Fact]
    public async Task The_close_button_only_hides_the_window()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        var (closed, visible, visibleAgain) = await session.Dispatch(() =>
        {
            var window = OpenWindow();
            bool closed = false;
            window.Closed += (_, _) => closed = true;

            Close(window, WindowCloseReason.WindowClosing);
            bool visible = window.IsVisible;
            if (!closed) window.Show();
            return (closed, visible, window.IsVisible);
        }, TestContext.Current.CancellationToken);

        Assert.False(closed);
        Assert.False(visible);
        Assert.True(visibleAgain);
    }

    // Avalonia gives a shutdown the first reason, and a sign-out the second.
    [Theory]
    [InlineData(WindowCloseReason.OSShutdown, false)]
    [InlineData(WindowCloseReason.OSShutdown, true)]
    [InlineData(WindowCloseReason.ApplicationShutdown, false)]
    [InlineData(WindowCloseReason.ApplicationShutdown, true)]
    public async Task Shutting_down_and_signing_out_close_the_window(WindowCloseReason reason, bool hiddenBefore)
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        bool closed = await session.Dispatch(() =>
        {
            var window = OpenWindow();
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            if (hiddenBefore) Close(window, WindowCloseReason.WindowClosing);

            Close(window, reason);
            return closed;
        }, TestContext.Current.CancellationToken);

        Assert.True(closed);
    }

    [Fact]
    public async Task A_flyout_that_was_closed_can_be_shown_again()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(() =>
        {
            var flyout = new ReusableWindow<FlyoutWindow>(() => new FlyoutWindow());
            var first = flyout.Get();
            first.ShowNotice(Notice);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(first, flyout.Get());

            Close(first, WindowCloseReason.OSShutdown);
            flyout.Get().ShowNotice(Notice);
            Dispatcher.UIThread.RunJobs();

            Assert.NotSame(first, flyout.Get());
            Assert.True(flyout.Get().IsVisible);
            flyout.Get().Close();
        }, TestContext.Current.CancellationToken);
    }

    private static Window OpenWindow()
    {
        var window = new Window();
        window.Closing += MainWindow.HideInsteadOfClosing;
        window.Show();
        return window;
    }

    /// <summary>
    /// Closes a window the way Avalonia's desktop lifetime does, with the reason Windows gave. Only
    /// Avalonia itself can give a reason, so this calls the method the lifetime calls.
    /// </summary>
    private static void Close(Window window, WindowCloseReason reason) =>
        typeof(Window).GetMethod("CloseCore", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [reason, false, false]);
}
