using Avalonia;
using Avalonia.Input;
using OpenSSC.ViewModels.Features.Lighting;

namespace OpenSSC.Views.Features;

/// <summary>
/// The DJ effects card. The pad is a click target, not a drag surface: pressing sends one touch at
/// that point and releasing lifts it there. Dragging is ignored (see <see cref="DjEffectViewModel"/>).
/// </summary>
public partial class DjEffectView : FeatureView
{
    public DjEffectView()
    {
        InitializeComponent();
        Pad.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(Pad).Properties.IsLeftButtonPressed) return;
            e.Pointer.Capture(Pad);
            Report(e, (vm, x, y) => vm.PadPressed(x, y));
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
    }

    private void Report(PointerEventArgs e, Action<DjEffectViewModel, double, double> action)
    {
        if (DataContext is not DjEffectViewModel vm || Pad.Bounds.Width <= 0 || Pad.Bounds.Height <= 0) return;
        var p = e.GetPosition(Pad);
        double x = Math.Clamp(p.X / Pad.Bounds.Width, 0, 1), y = Math.Clamp(p.Y / Pad.Bounds.Height, 0, 1);
        action(vm, x, y);
        Touch.Margin = new Thickness(x * Pad.Bounds.Width - Touch.Width / 2, y * Pad.Bounds.Height - Touch.Height / 2, 0, 0);
    }
}
