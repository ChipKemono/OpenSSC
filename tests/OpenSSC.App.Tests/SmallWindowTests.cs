using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using OpenSSC.ViewModels.Features.Sound;
using OpenSSC.Views.Features;

namespace OpenSSC.AppTests;

/// <summary>Every control can be used in the smallest window the app allows.</summary>
[Collection("Headless UI")]
public class SmallWindowTests
{
    [Fact]
    public Task EveryControlCanBeReachedAtTheMinimumSize() => HeadlessUi.RunAsync(async () =>
    {
        var problems = new List<string>();
        await using var demo = await HeadlessUi.ShowDemoAsync(820, 540);
        Assert.Equal((820, 540), (demo.Window.MinWidth, demo.Window.MinHeight));
        foreach (var page in demo.Pages())
        {
            foreach (var card in demo.Window.GetVisualDescendants().OfType<FASettingsExpander>().Where(c => c.ItemCount > 0)) card.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            foreach (var control in demo.Window.GetVisualDescendants().OfType<Control>().ToList())
            {
                if (control is not (Button or ComboBox or Slider or TextBox) || control is RepeatButton || !control.IsEffectivelyVisible) continue;
                if (!await CanReachAsync(control, demo.Window))
                    problems.Add($"{page}: {control.GetType().Name} in {control.FindAncestorOfType<FeatureView>()?.GetType().Name ?? "the window"}");
            }
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    });

    /// <summary>Ten bands is the most a known device has. The width is what a card leaves for them in the smallest window.</summary>
    [Theory]
    [InlineData(12)]
    [InlineData(24)]
    public Task TenEqualiserBandsScrollInTheSmallestWindow(double fontSize) => HeadlessUi.RunAsync(async () =>
    {
        var view = new EqBandsView { Bands = Enumerable.Range(1, 10).Select(i => new EqBandViewModel($"{i}k", -10, 10, () => { })).ToArray() };
        view.Styles.Add(new Style(x => x.OfType<TextBlock>()) { Setters = { new Setter(TextBlock.FontSizeProperty, fontSize) } });
        var window = HeadlessUi.Show(new StackPanel { Children = { view } }, 372, 400);

        var sliders = view.GetVisualDescendants().OfType<Slider>().ToList();
        Assert.Equal(10, sliders.Count);
        foreach (var slider in sliders) Assert.True(await CanReachAsync(slider, window), $"band {sliders.IndexOf(slider) + 1}");
        var labels = view.GetVisualDescendants().OfType<TextBlock>().ToList();
        foreach (var label in labels) Assert.True(await CanReachAsync(label, window), $"\"{label.Text}\" is covered");
        Assert.All(labels, l => Assert.True(l.Bounds.Width >= l.DesiredSize.Width && l.Bounds.Right <= ((Visual)l.Parent!).Bounds.Width + 0.5, $"\"{l.Text}\" is cut off"));

        // With enough room they share it, and nothing scrolls.
        window.Width = 1000;
        Dispatcher.UIThread.RunJobs();
        var scroller = view.GetVisualDescendants().OfType<ScrollViewer>().Single();
        Assert.Equal(scroller.Viewport.Width, scroller.Extent.Width);
        window.Close();
    });

    /// <summary>Scrolls to the control and checks that a click would land on it: a slider is used by its thumb, everything else in the middle.</summary>
    private static async Task<bool> CanReachAsync(Control control, Window window)
    {
        Control target = control is Slider ? control.GetVisualDescendants().OfType<Thumb>().First() : control;
        try
        {
            // Cards slide open, which pushes what is below them out of view again: keep scrolling until they're done.
            await Eventually.TrueAsync(() =>
            {
                control.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(); // hit testing works on the last frame
                return window.InputHitTest(target.Centre(window), enabledElementsOnly: false) is Visual hit && (hit == target || target.IsVisualAncestorOf(hit));
            }, seconds: 2);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
