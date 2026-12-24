using Avalonia.Threading;
using OpenSSC.Flyouts;
using OpenSSC.Services;
using OpenSSC.ViewModels;

namespace OpenSSC.AppTests;

[Collection("Headless UI")]
public class FlyoutTests
{
    [Fact]
    public Task A_flyout_that_was_closed_can_be_shown_again() => HeadlessUi.RunAsync(() =>
    {
        var notice = new DeviceNotice(NoticeKind.LowBattery, Glyphs.Speaker, Text: "Low battery");
        var flyout = new ReusableWindow<FlyoutWindow>(() => new FlyoutWindow());
        var first = flyout.Get();
        first.ShowNotice(notice);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(first, flyout.Get());

        first.Close();
        flyout.Get().ShowNotice(notice);
        Dispatcher.UIThread.RunJobs();

        Assert.NotSame(first, flyout.Get());
        Assert.True(flyout.Get().IsVisible);
        flyout.Get().Close();
        return Task.CompletedTask;
    });
}
