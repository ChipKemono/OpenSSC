using Avalonia;
using Avalonia.Automation;
using Avalonia.Input;
using OpenSSC.ViewModels.Features.Lighting;

namespace OpenSSC.Views.Features;

/// <summary>
/// The DJ effects card. The pad is a click target, not a drag surface: pressing sends one touch at
/// that point and releasing lifts it there. Dragging is ignored (see <see cref="DjEffectViewModel"/>).
/// Enter and Space press the pad at the marker, exactly as a click there would; the arrow keys only
/// move the marker and send nothing.
/// </summary>
public partial class DjEffectView : FeatureView
{
    /// <summary>How far one press of an arrow key moves the marker, as a part of the pad.</summary>
    private const double MarkerStep = 0.05;

    /// <summary>From 0 (left, top) to 1 (right, bottom).</summary>
    private Point _marker = new(0.5, 0.5);

    /// <summary>The key that is holding the pad down. Holding a key repeats it, which must not press the pad again.</summary>
    private Key? _heldKey;

    public DjEffectView()
    {
        InitializeComponent();
        Pad.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(Pad).Properties.IsLeftButtonPressed) return;
            e.Pointer.Capture(Pad);
            if (DataContext is not DjEffectViewModel vm || Pad.Bounds.Width <= 0 || Pad.Bounds.Height <= 0) return;
            var p = e.GetPosition(Pad);
            MoveMarker(p.X / Pad.Bounds.Width, p.Y / Pad.Bounds.Height);
            vm.PadPressed(_marker.X, _marker.Y);
        };
        Pad.PointerReleased += (_, e) =>
        {
            if (DataContext is DjEffectViewModel vm) vm.PadReleased();
            e.Pointer.Capture(null);
        };
        Pad.PointerCaptureLost += (_, _) =>
        {
            if (DataContext is DjEffectViewModel vm) vm.PadReleased();
        };
        Pad.KeyDown += OnPadKeyDown;
        Pad.KeyUp += (_, e) =>
        {
            if (e.Key == _heldKey) ReleaseKey();
        };
        Pad.LostFocus += (_, _) => ReleaseKey();
        Pad.SizeChanged += (_, _) => MoveMarker(_marker.X, _marker.Y);
    }

    private void OnPadKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not DjEffectViewModel vm || e.KeyModifiers != KeyModifiers.None) return;
        (double X, double Y) step = e.Key switch
        {
            Key.Left => (-MarkerStep, 0),
            Key.Right => (MarkerStep, 0),
            Key.Up => (0, -MarkerStep),
            Key.Down => (0, MarkerStep),
            _ => (0, 0),
        };
        if (step != (0, 0))
        {
            e.Handled = true;
            // The pad lifts where it was pressed, so the marker stays there until then.
            if (!vm.IsPadActive) MoveMarker(_marker.X + step.X, _marker.Y + step.Y);
        }
        else if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            if (_heldKey is not null || vm.IsPadActive) return;
            _heldKey = e.Key;
            vm.PadPressed(_marker.X, _marker.Y);
        }
    }

    private void ReleaseKey()
    {
        if (_heldKey is null) return;
        _heldKey = null;
        if (DataContext is DjEffectViewModel vm) vm.PadReleased();
    }

    private void MoveMarker(double x, double y)
    {
        _marker = new Point(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));
        Touch.Margin = new Thickness(_marker.X * Pad.Bounds.Width - Touch.Width / 2, _marker.Y * Pad.Bounds.Height - Touch.Height / 2, 0, 0);
        AutomationProperties.SetItemStatus(Pad, $"{_marker.X * 100:F0}% across, {(1 - _marker.Y) * 100:F0}% up");
    }
}
