using OpenSSC.Core.Catalog;
using OpenSSC.Flyouts;
using OpenSSC.ViewModels;

namespace OpenSSC.Services;

/// <summary>Shows notices about devices, in a flyout above the taskbar.</summary>
/// <param name="open">Shows OpenSSC's window. Not used here: clicks pass through a flyout.</param>
public sealed class NoticeDisplay(Action open) : IDisposable
{
    private readonly ReusableWindow<FlyoutWindow> _flyout = new(() => new FlyoutWindow());
    private readonly Action _open = open;

    /// <param name="category">What kind of device it is, when that is known.</param>
    /// <param name="isOnly">False when another device is connected, so the notice has to say which one it is about.</param>
    public void Show(DeviceNotice notice, string device, DeviceCategory? category, bool isOnly) =>
        _flyout.Get().ShowNotice(isOnly ? notice : notice.Naming(device));

    public void Dispose() { }
}
