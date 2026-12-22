using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

        public void Down(Key key) => Send(() => Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null));
        public void Up(Key key) => Send(() => Window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null));

        public void Press(Key key, int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                Down(key);
                Up(key);
            }
        }

        private static void Send(Action input)
        {
            input();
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
    public Task ArrowKeysMoveTheMarkerAndSpacePressesLikeAClick() => HeadlessUi.RunAsync(() =>
    {
        var card = Card.Open();
        for (int i = 0; i < 10 && !card.Pad.IsFocused; i++) card.Press(Key.Tab);
        Assert.True(card.Pad.IsFocused);
        Assert.True(card.Marker.IsVisible);
        Assert.Contains(card.Window.GetVisualDescendants().OfType<AdornerLayer>().SelectMany(l => l.Children), a => AdornerLayer.GetAdornedElement(a) == card.Pad);
        var peer = ControlAutomationPeer.CreatePeerForElement(card.Pad);
        Assert.Equal(("DJ pad", AutomationControlType.Button, "50% across, 50% up"), (peer.GetName(), peer.GetAutomationControlType(), peer.GetItemStatus()));

        var start = card.Marker.Bounds.Center;
        card.Press(Key.Right, 2);
        card.Press(Key.Up);
        Assert.True(card.Marker.Bounds.Center.X > start.X && card.Marker.Bounds.Center.Y < start.Y);
        Assert.Equal("60% across, 55% up", peer.GetItemStatus());
        Assert.Empty(card.Channel.Sent);

        foreach (var key in new[] { Key.Space, Key.Enter })
        {
            card.Channel.Sent.Clear();
            card.Down(key);
            card.Down(key); // a key that is held down repeats
            card.Down(Key.Left);
            Assert.Equal([DownAt60_55], card.Channel.Sent);
            card.Up(Key.Left);
            card.Up(key);
            Assert.Equal([DownAt60_55, UpAt60_55], card.Channel.Sent);
        }

        // Exactly what a click at that point sends.
        card.Channel.Sent.Clear();
        card.Drag(0.6, 0.45);
        Assert.Equal([DownAt60_55, UpAt60_55], card.Channel.Sent);
        card.Window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task LeavingThePadWhileAKeyIsHeldLiftsIt() => HeadlessUi.RunAsync(() =>
    {
        var card = Card.Open();
        card.Pad.Focus();
        card.Down(Key.Space);
        Assert.True(card.Effects.IsPadActive);
        card.Press(Key.Tab);
        Assert.False(card.Pad.IsFocused);
        Assert.False(card.Effects.IsPadActive);
        card.Up(Key.Space);
        Assert.Equal(["7C00008080", "7C00018080"], card.Channel.Sent);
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
