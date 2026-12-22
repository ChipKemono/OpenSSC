using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using OpenSSC.Views.Features;

namespace OpenSSC.AppTests;

/// <summary>Where the Tab key goes on every page.</summary>
[Collection("Headless UI")]
public class TabOrderTests
{
    [Fact]
    public Task TabReachesEveryControlAndNothingElse() => HeadlessUi.RunAsync(async () =>
    {
        var problems = new List<string>();
        await using var demo = await HeadlessUi.ShowDemoAsync();
        foreach (var page in demo.Pages())
        {
            foreach (var card in demo.Window.GetVisualDescendants().OfType<FASettingsExpander>().Where(c => c.ItemCount > 0)) card.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();

            var visited = Walk(demo.Window, page, problems);
            foreach (var control in demo.Window.GetVisualDescendants().OfType<Control>())
            {
                if (control is not (Button or ComboBox or Slider or TextBox) || !control.IsEffectivelyVisible || !control.IsEffectivelyEnabled) continue;
                if (control.FindAncestorOfType<ScrollBar>() is not null) continue;
                bool isPart = control is RepeatButton { TemplatedParent: Slider } || IsHeaderOfEmptyCard(control);
                if (visited.Contains(control) == isPart)
                    problems.Add($"{page}: {Describe(control)} {(isPart ? "does nothing, but takes the focus" : "can't be reached")}");
            }
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    });

    /// <summary>
    /// Presses Tab until the focus is back where it started, and checks that each stop has a focus frame around it
    /// (a text box shows its caret and an accent line instead).
    /// </summary>
    private static HashSet<Control> Walk(Window window, string page, List<string> problems)
    {
        var visited = new HashSet<Control>();
        while (true)
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Dispatcher.UIThread.RunJobs();
            if (window.FocusManager?.GetFocusedElement() is not Control focused || !visited.Add(focused)) return visited;
            bool marked = AdornerLayer.GetAdornerLayer(focused)?.Children
                .Any(a => a.IsVisible && AdornerLayer.GetAdornedElement(a) is { } target && (target == focused || focused.IsVisualAncestorOf(target))) ?? false;
            if (!marked && focused is not TextBox) problems.Add($"{page}: {Describe(focused)} doesn't show that it has the focus");
        }
    }

    private static bool IsHeaderOfEmptyCard(Control control) =>
        control is ToggleButton { TemplatedParent: Expander expander } && expander.TemplatedParent is FASettingsExpander { ItemCount: 0 };

    private static string Describe(Control control) => $"{control.GetType().Name} in {control.FindAncestorOfType<FeatureView>()?.GetType().Name ?? "the window"}";
}
