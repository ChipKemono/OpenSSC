using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenSSC.Core.Sessions;
using OpenSSC.ViewModels.Features.Lighting;
using OpenSSC.Views.Features;

namespace OpenSSC.AppTests;

/// <summary>
/// The DJ pad with the mouse and with the keyboard. What it sends matters: a stream of messages made a
/// real speaker cut out, so only a press and its release may be sent.
/// </summary>
[Collection("Headless UI")]
public class DjPadTests
{
    private const string DownAt60_55 = "7C0000998C", UpAt60_55 = "7C0001998C";

    private sealed record Card(FakeChannel Channel, DjEffectViewModel Effects, Border Pad, Ellipse Marker, Window Window)
    {
        public static Card Open()
        {
            var channel = new FakeChannel(ProtocolGeneration.Gen2);
            var effects = new DjEffectViewModel(channel.Context()) { IsAvailable = true };
            effects.SelectedEffect = effects.Effects[1];
            channel.Sent.Clear();
            var view = new DjEffectView { DataContext = effects };
            var window = HeadlessUi.Show(view);
            var pad = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Pad");
            return new Card(channel, effects, pad, pad.GetVisualDescendants().OfType<Ellipse>().Single(), window);
        }

        /// <summary>Presses the pad at a point, moves the mouse and lets go.</summary>
        public void Drag(double x, double y)
        {
            var point = Pad.TranslatePoint(new Point(Pad.Bounds.Width * x, Pad.Bounds.Height * y), Window)!.Value;
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(); // hit testing works on the last frame
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseMove(point + new Point(30, 10));
            Window.MouseUp(point + new Point(30, 10), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [Fact]
    public Task AClickSendsOneTouchAndDraggingAddsNothing() => HeadlessUi.RunAsync(() =>
    {
        var card = Card.Open();
        card.Drag(0.6, 0.45);
        Assert.Equal([DownAt60_55, UpAt60_55], card.Channel.Sent);
        card.Window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public void TheDescriptionDoesNotPromiseDragging()
    {
        var effects = new DjEffectViewModel(new FakeChannel(ProtocolGeneration.Gen2).Context());
        Assert.DoesNotContain("drag", effects.Description, StringComparison.OrdinalIgnoreCase);
    }
}
