using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using OpenSSC.Core.Simulation;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.ViewModels.Features.MusicCentre;
using OpenSSC.Views;
using OpenSSC.Views.Features;
using static OpenSSC.AppTests.TestSupport;

namespace OpenSSC.AppTests;

/// <summary>What the Enter and Escape keys do.</summary>
[Collection("Headless UI")]
public class KeyboardTests
{
    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        window.KeyRelease(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task EscapeLeavesTheSettingsForTheDeviceBefore() => HeadlessUi.RunAsync(async () =>
    {
        await using var demo = await HeadlessUi.ShowDemoAsync();
        var device = demo.Registry.Devices.Last(d => d.IsConnected);
        demo.Main.SelectedDevice = device;
        demo.Main.OpenSettingsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var button = demo.Window.GetVisualDescendants().OfType<SettingsView>().Single().GetVisualDescendants().OfType<Button>()
            .First(b => Equals(b.Content, PlatformText.TestNotice));
        Assert.True(button.Focus());

        Press(demo.Window, Key.Escape, PhysicalKey.Escape);
        Assert.False(demo.Main.IsSettingsOpen);
        Assert.Same(device, demo.Main.SelectedDevice);
        Assert.Same(device, (demo.Window.FocusManager?.GetFocusedElement() as ListBoxItem)?.DataContext);

        // On a device's page there is nothing to leave.
        Press(demo.Window, Key.Escape, PhysicalKey.Escape);
        Assert.Same(device, demo.Main.SelectedDevice);
    });

    [Fact]
    public Task EscapeClosesADialogBeforeTheSettings() => HeadlessUi.RunAsync(async () =>
    {
        await using var demo = await HeadlessUi.ShowDemoAsync();
        demo.Main.OpenSettingsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var answer = new DialogService(() => demo.Window).ConfirmAsync("A question", "From a device", "Yes");
        await WaitUntil(() => demo.Window.GetVisualDescendants().OfType<FAContentDialog>().Any());
        await Task.Delay(300); // it opens with an animation

        Press(demo.Window, Key.Escape, PhysicalKey.Escape);
        Assert.False(await answer.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.True(demo.Main.IsSettingsOpen);

        Press(demo.Window, Key.Escape, PhysicalKey.Escape);
        Assert.False(demo.Main.IsSettingsOpen);
    });

    [Fact]
    public Task EnterSavesATextAndEscapeRestoresIt() => HeadlessUi.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("SRS-MC1", SimulatedMusicCentre.Mc1Speaker());
        await using var device = await ConnectAsync(endpoint);
        var name = device.Sections.SelectMany(s => s.Features).OfType<DeviceControlGroupViewModel>().SelectMany(c => c.Rows).Single(r => r.IsText);
        var view = new DeviceControlEditorView { DataContext = name };
        var window = HeadlessUi.Show(view);
        var box = view.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.Equal("Kitchen", box.Text);
        box.Focus();

        box.Text = "Oops";
        Press(window, Key.Escape, PhysicalKey.Escape);
        Assert.Equal("Kitchen", box.Text);

        box.Text = "Study";
        Press(window, Key.Enter, PhysicalKey.Enter);
        await WaitUntil(() =>
        {
            lock (endpoint.Device.ReceivedFrames) return endpoint.Device.ReceivedFrames.Any(f => Convert.ToHexString(f.Payload) == "38310021010553" + "74756479");
        });
        Assert.Equal("Study", box.Text);
        window.Close();
    });
}
