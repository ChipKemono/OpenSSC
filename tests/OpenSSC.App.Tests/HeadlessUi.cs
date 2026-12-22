using System.Collections;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using FluentAvalonia.UI.Windowing;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC.AppTests;

/// <summary>
/// Shared set-up for tests that look at or operate real views on Avalonia's headless platform.
/// Such tests belong to the "Headless UI" collection: two headless sessions can't start at once.
/// </summary>
internal static class HeadlessUi
{
    /// <summary>Runs the test body on the UI thread of a new headless app.</summary>
    public static async Task RunAsync(Func<Task> body)
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(async () =>
        {
            await body();
            return true;
        }, TestContext.Current.CancellationToken);
    }

    /// <summary>The main window with every simulated device, once all of them have shown their cards.</summary>
    public static async Task<DemoWindow> ShowDemoAsync(double width = 1280, double height = 1500)
    {
        var registry = new DeviceRegistry(new AppSettings(), new FakeDialogs(), demo: true);
        await registry.StartAsync();
        var main = new MainWindowViewModel(registry, new SettingsViewModel(new AppSettings(), _ => { }, () => Task.CompletedTask));
        ForgetWindows();
        var window = new MainWindow { DataContext = main, Width = width, Height = height };
        window.Show();
        await TestSupport.WaitUntil(() => registry.Devices.Count == 7 &&
            registry.Devices.Where(d => d.Endpoint.IsConnected).All(d => d.IsConnected && !d.IsLoadingFeatures), seconds: 20);
        await Task.Delay(400);
        return new DemoWindow(registry, main, window);
    }

    /// <summary>
    /// FluentAvalonia lists a main window by its handle until Windows destroys it. Headless windows all have the same
    /// handle and are never destroyed, so without this only one test per run could open the main window.
    /// </summary>
    public static void ForgetWindows()
    {
        var list = typeof(FAAppWindow).Assembly.GetType("FluentAvalonia.UI.Windowing.Win32WindowManager")
            ?.GetField("_appWindowRegistry", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as IDictionary;
        Assert.NotNull(list);
        list.Clear();
    }

    /// <summary>Shows one view in a plain window.</summary>
    public static Window Show(Control view, double width = 1000, double height = 700)
    {
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    /// <summary>The middle of a control, in its window's coordinates.</summary>
    public static Point Centre(this Visual control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
}

internal sealed record DemoWindow(DeviceRegistry Registry, MainWindowViewModel Main, MainWindow Window) : IAsyncDisposable
{
    /// <summary>Opens every page in turn: each tab of each device, then the settings.</summary>
    public IEnumerable<string> Pages()
    {
        foreach (var device in Registry.Devices)
        {
            Main.SelectedDevice = device;
            if (device.Sections.Count == 0)
            {
                Dispatcher.UIThread.RunJobs();
                yield return device.Name;
            }
            foreach (var section in device.Sections.ToList())
            {
                device.SelectedSection = section;
                Dispatcher.UIThread.RunJobs();
                yield return $"{device.Name}, {section.Title}";
            }
        }
        Main.OpenSettingsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        yield return "Settings";
    }

    public async ValueTask DisposeAsync()
    {
        await Registry.DisposeAsync();
        Window.Close();
        HeadlessUi.ForgetWindows();
    }
}
