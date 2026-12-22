using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSSC.Services;
using OpenSSC.Views;

namespace OpenSSC.AppTests;

/// <summary>A window comes back where it was. Uses a plain window and a settings file in a temporary folder.</summary>
[Collection("Headless UI")]
public sealed class WindowMemoryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("OpenSSC.Tests.").FullName;

    private string FilePath => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task The_window_opens_where_it_was_closed()
    {
        await OnUiThread(() =>
        {
            var window = Open();
            Assert.Equal(new Size(1000, 700), window.ClientSize);
            Assert.False(File.Exists(FilePath));

            window.Position = new PixelPoint(120, 80);
            window.Width = 900;
            window.Height = 600;
            Dispatcher.UIThread.RunJobs();
            CloseByUser(window);
            window.Close();

            Assert.Equal(new WindowPlacement(120, 80, 900, 600, false), AppSettings.Load(FilePath).Window);
            var again = Open();
            Assert.Equal(new PixelPoint(120, 80), again.Position);
            Assert.Equal(new Size(900, 600), again.ClientSize);
            again.Close();
        });
    }

    [Fact]
    public async Task A_maximised_window_remembers_what_it_goes_back_to()
    {
        await OnUiThread(() =>
        {
            var window = Open();
            window.Position = new PixelPoint(120, 80);
            Dispatcher.UIThread.RunJobs();

            // In the order in which Avalonia reports it on Windows: the state comes last.
            window.Position = new PixelPoint(-8, -8);
            window.Width = 1920;
            window.Height = 1040;
            window.WindowState = WindowState.Maximized;
            Dispatcher.UIThread.RunJobs();
            CloseByUser(window);
            window.Close();

            Assert.Equal(new WindowPlacement(120, 80, 1000, 700, true), AppSettings.Load(FilePath).Window);
            var again = Open();
            Assert.Equal(WindowState.Maximized, again.WindowState);
            again.Close();
        });
    }

    /// <summary>Windows puts a minimised window far off the screen.</summary>
    [Fact]
    public async Task A_minimised_window_remembers_where_it_was_before()
    {
        await OnUiThread(() =>
        {
            var window = Open();
            window.Position = new PixelPoint(120, 80);
            Dispatcher.UIThread.RunJobs();

            window.Position = new PixelPoint(-32000, -32000);
            window.WindowState = WindowState.Minimized;
            Dispatcher.UIThread.RunJobs();
            window.Close();

            Assert.Equal(new WindowPlacement(120, 80, 1000, 700, false), AppSettings.Load(FilePath).Window);
        });
    }

    private static async Task OnUiThread(Action body)
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(body, TestContext.Current.CancellationToken);
    }

    private Window Open()
    {
        var window = new Window { Width = 1000, Height = 700, MinWidth = 400, MinHeight = 300 };
        WindowMemory.Attach(window, AppSettings.Load(FilePath));
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    /// <summary>As the app does it: the window hides, and is only closed when OpenSSC exits.</summary>
    private static void CloseByUser(Window window)
    {
        window.Closing += MainWindow.HideInsteadOfClosing;
        window.Close();
        Assert.False(window.IsVisible);
        window.Closing -= MainWindow.HideInsteadOfClosing;
    }
}
