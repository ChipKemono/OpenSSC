using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC.AppTests;

/// <summary>Clicks real controls on the settings page, headlessly. Shares a collection with the snapshot test: two headless sessions can't start at once.</summary>
[Collection("Headless UI")]
public class SettingsViewTests
{
    [Fact]
    public async Task TestFlyoutButtonShowsAFlyout()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        int shown = await session.Dispatch(() =>
        {
            int count = 0;
            var view = new SettingsView { DataContext = new SettingsViewModel(new AppSettings(), _ => count++, () => Task.CompletedTask) };
            var window = new Window { Content = view, Width = 1000, Height = 900 };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var button = view.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Show a test flyout"));
            var centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseDown(centre, MouseButton.Left);
            window.MouseUp(centre, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.Close();
            return count;
        }, TestContext.Current.CancellationToken);

        Assert.Equal(1, shown);
    }
}
