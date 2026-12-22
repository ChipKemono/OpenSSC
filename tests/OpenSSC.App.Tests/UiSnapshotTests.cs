using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC.AppTests;

/// <summary>Builds the real app with Avalonia's headless platform and Skia rendering.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<global::OpenSSC.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Renders every page of the demo devices headlessly. Fails on binding errors (a typo in a XAML
/// binding, or a view bound to the wrong view-model) and writes PNG snapshots to snapshots/ so
/// the layout can be reviewed without hardware.
/// </summary>
[Collection("Headless UI")]
public class UiSnapshotTests
{
    [Fact]
    public async Task EveryPageRendersWithoutBindingErrors()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        string folder = SnapshotFolder();
        var errors = await session.Dispatch(async () =>
        {
            var sink = new BindingErrorSink();
            Logger.Sink = sink;
            Application.Current!.RequestedThemeVariant = ThemeVariant.Light;

            var registry = new DeviceRegistry(new AppSettings(), new FakeDialogs(), demo: true);
            await registry.StartAsync();
            var main = new MainWindowViewModel(registry, new SettingsViewModel(new AppSettings(), _ => { }, () => Task.CompletedTask));
            var window = new MainWindow
            {
                DataContext = main,
                Width = 1280,
                Height = 1500,
                Background = new SolidColorBrush(Color.Parse("#F3F3F3")),
            };
            window.Show();

            await TestSupport.WaitUntil(() => registry.Devices.Count == 7 &&
                registry.Devices.Where(d => d.Endpoint.IsConnected).All(d => d.IsConnected && !d.IsLoadingFeatures), seconds: 20);
            await Task.Delay(400);

            foreach (var device in registry.Devices)
            {
                main.SelectedDevice = device;
                if (device.Sections.Count == 0) Save(window, folder, device.Name);
                foreach (var section in device.Sections.ToList())
                {
                    device.SelectedSection = section;
                    Save(window, folder, $"{device.Name} - {section.Title}");
                }
            }
            main.OpenSettingsCommand.Execute(null);
            Save(window, folder, "Settings");

            await registry.DisposeAsync();
            window.Close();
            return sink.Errors;
        }, TestContext.Current.CancellationToken);

        File.WriteAllLines(Path.Combine(folder, "binding-errors.txt"), errors);
        Assert.Empty(errors);
        Assert.True(Directory.GetFiles(folder, "*.png").Length >= 15);
    }

    private static void Save(MainWindow window, string folder, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var frame = window.CaptureRenderedFrame();
        var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == '&' ? '_' : c));
#pragma warning disable CS0618 // the replacement overload is not in every Avalonia 12 build yet
        frame?.Save(Path.Combine(folder, safe + ".png"));
#pragma warning restore CS0618
    }

    private static string SnapshotFolder([CallerFilePath] string sourceFile = "")
    {
        var folder = Path.Combine(Path.GetDirectoryName(sourceFile)!, "snapshots");
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.GetFiles(folder, "*.png")) File.Delete(old);
        return folder;
    }

    /// <summary>Collects binding warnings and errors from Avalonia's log.</summary>
    private sealed class BindingErrorSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning && area == LogArea.Binding;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (!IsEnabled(level, area)) return;
            var message = messageTemplate;
            foreach (var value in propertyValues)
            {
                int start = message.IndexOf('{');
                int end = start < 0 ? -1 : message.IndexOf('}', start);
                if (end < 0) break;
                message = message[..start] + value + message[(end + 1)..];
            }
            lock (Errors) Errors.Add($"{source?.GetType().Name}: {message}");
        }
    }
}
