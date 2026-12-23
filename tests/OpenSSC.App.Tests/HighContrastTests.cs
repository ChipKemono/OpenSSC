using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.Styling;
using OpenSSC.Flyouts;
using OpenSSC.ViewModels;

namespace OpenSSC.AppTests;

/// <summary>The flyouts use the colours of a Windows contrast theme.</summary>
[Collection("Headless UI")]
public class HighContrastTests
{
    private static Color Theme(string key) => (Color)Application.Current!.FindResource(FluentAvaloniaTheme.HighContrastTheme, key)!;
    private static Color Of(IBrush? brush) => ((ISolidColorBrush)brush!).Color;
    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [Fact]
    public Task TheFlyoutUsesTheContrastColours() => HeadlessUi.RunAsync(() =>
    {
        Application.Current!.RequestedThemeVariant = FluentAvaloniaTheme.HighContrastTheme;
        var flyout = new FlyoutWindow();
        flyout.ShowNotice(new DeviceNotice(NoticeKind.Charging, Glyphs.Volume, Value: "60", Progress: 60));
        Dispatcher.UIThread.RunJobs();

        var surface = Named<Border>(flyout, "Surface");
        Assert.Equal((Theme("SystemColorWindowColor"), Theme("SystemColorWindowTextColor")), (Of(surface.Background), Of(surface.BorderBrush)));
        foreach (string name in new[] { "GlyphText", "LabelText", "ValueText" })
            Assert.Equal(Theme("SystemColorWindowTextColor"), Of(Named<TextBlock>(flyout, name).Foreground));

        var bars = Named<Grid>(flyout, "Track").GetVisualDescendants().OfType<Border>().Select(b => Of(b.Background)).ToList();
        Assert.Equal([Theme("SystemColorGrayTextColor"), Theme("SystemColorHighlightColor")], bars);
        flyout.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheFastPairPopupUsesTheContrastColours() => HeadlessUi.RunAsync(() =>
    {
        Application.Current!.RequestedThemeVariant = FluentAvaloniaTheme.HighContrastTheme;
        var popup = new NearbyDevicePopup();
        popup.Show();
        Dispatcher.UIThread.RunJobs();
        var surface = Named<Border>(popup, "Surface");
        Assert.Equal((Theme("SystemColorWindowColor"), Theme("SystemColorWindowTextColor")), (Of(surface.Background), Of(surface.BorderBrush)));
        popup.Close();
        return Task.CompletedTask;
    });
}
