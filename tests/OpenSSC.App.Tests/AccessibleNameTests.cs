using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Catalog;
using OpenSSC.Flyouts;
using OpenSSC.ViewModels;
using OpenSSC.Views;
using OpenSSC.Views.Features;

namespace OpenSSC.AppTests;

/// <summary>What a screen reader calls each control.</summary>
[Collection("Headless UI")]
public class AccessibleNameTests
{
    [Fact]
    public Task EveryInteractiveControlHasAName() => HeadlessUi.RunAsync(async () =>
    {
        var problems = new SortedSet<string>();
        await using (var demo = await HeadlessUi.ShowDemoAsync())
        {
            foreach (var page in demo.Pages())
            {
                foreach (var card in demo.Window.GetVisualDescendants().OfType<FASettingsExpander>().Where(c => c.ItemCount > 0)) card.IsExpanded = true;
                foreach (var bar in demo.Window.GetVisualDescendants().OfType<FAInfoBar>()) bar.IsOpen = true;
                Dispatcher.UIThread.RunJobs();
                Check(demo.Window, page, problems);
            }
        }

        Check(HeadlessUi.Show(new EmptyStateView()), "Empty page", problems);

        var offer = new NearbyDeviceViewModel(new NearbyDevice("id1", "WH-1000XM5", ModelCatalog.Match("WH-1000XM5"), "0A1B2C"), new NoPairing(), _ => { });
        var popup = new NearbyDevicePopup();
        popup.Offer(offer);
        Dispatcher.UIThread.RunJobs();
        Check(popup, "Fast Pair pop-up", problems);
        popup.Close();

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    });

    private static void Check(Visual root, string page, SortedSet<string> problems)
    {
        var names = new HashSet<(object?, Type, string)>();
        foreach (var control in root.GetVisualDescendants().OfType<Control>().Where(IsInteractive))
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(control);
            string name = peer.GetName() ?? "";
            var card = control.FindAncestorOfType<FeatureView>();
            string where = $"{page}, {card?.GetType().Name ?? "outside the cards"}: {control.GetType().Name} \"{name}\"";

            // Hidden from screen readers: fine for a part of another control, as long as the keyboard can't land on it.
            if (AutomationProperties.GetAccessibilityView(control) == AccessibilityView.Raw)
            {
                if (control.Focusable) problems.Add($"{where} takes focus but is hidden from screen readers");
                continue;
            }
            if (string.IsNullOrWhiteSpace(name)) problems.Add($"{where} has no name");
            else if (name.Any(c => char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.PrivateUse)) problems.Add($"{where} is called after an icon");
            else if (name.Contains(" { ") || name.StartsWith("OpenSSC.", StringComparison.Ordinal) || name.StartsWith("Avalonia.", StringComparison.Ordinal))
                problems.Add($"{where} is called after a type");
            else if (card is not null && !names.Add((card, control.GetType(), name))) problems.Add($"{where} isn't the only one with that name");

            if (control is ToggleButton { TemplatedParent: Expander expander } && expander.TemplatedParent is FASettingsExpander { Header: string title } && name != title)
                problems.Add($"{where} should be called \"{title}\"");
        }
    }

    /// <summary>
    /// Buttons, lists and editors, and anything else that takes focus. Controls a card is hiding count too, because
    /// no simulated device shows them all. The exceptions are the unused editors of Music Centre rows, which have no
    /// setting to be named after, and the insides of a control that isn't on screen.
    /// </summary>
    private static bool IsInteractive(Control control)
    {
        if (!control.Focusable && control is not (Button or ComboBox or Slider or TextBox or ListBoxItem or TabStripItem)) return false;
        if (control.FindAncestorOfType<ScrollBar>() is not null) return false;
        return control.IsEffectivelyVisible || (control.TemplatedParent is null && control.FindAncestorOfType<DeviceControlEditorView>() is null);
    }

    private sealed class NoPairing : INearbyDevices
    {
        public event Action<FastPairAdvertisement>? DiscoverableDeviceSeen { add { } remove { } }
        public void StartScanning() { }
        public void StopScanning() { }
        public void Dispose() { }
        public Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken) =>
            Task.FromResult<NearbyDevice?>(null);
        public Task<PairingResult> PairAsync(string deviceId, Func<string, Task<bool>> confirmPin) => Task.FromResult(new PairingResult(false));
    }
}
