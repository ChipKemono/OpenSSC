using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenSSC.Core.Sessions;
using OpenSSC.ViewModels.Features.Sound;
using OpenSSC.Views.Features;

namespace OpenSSC.AppTests;

[Collection("Headless UI")]
public class EqualizerViewTests
{
    [Fact]
    public Task NothingCanBeChangedWhileTheEqualiserIsUnavailable() => HeadlessUi.RunAsync(() =>
    {
        // Capability 0x53: an equaliser with a separate bass mode.
        var equaliser = new EqualizerViewModel(new FakeChannel(ProtocolGeneration.Gen2, 0x53).Context()) { IsAvailable = true, HasBands = true };
        equaliser.Bands.Add(new EqBandViewModel("1k", -10, 10, () => { }));
        var view = new EqualizerView { DataContext = equaliser };
        var window = HeadlessUi.Show(view);

        var editors = view.GetVisualDescendants().OfType<Control>()
            .Where(c => c is (Button or ComboBox or Slider) && c.TemplatedParent is null).ToList();
        Assert.Equal(["Button", "ComboBox", "ComboBox", "Slider"], editors.Select(c => c.GetType().Name).Order());
        Assert.All(editors, c => Assert.True(c.IsEffectivelyEnabled, c.GetType().Name));

        equaliser.IsEnabled = false;
        Dispatcher.UIThread.RunJobs();
        Assert.All(editors, c => Assert.False(c.IsEffectivelyEnabled, c.GetType().Name));
        window.Close();
        return Task.CompletedTask;
    });
}
