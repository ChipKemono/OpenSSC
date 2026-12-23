using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Catalog;
using OpenSSC.Flyouts;
using OpenSSC.ViewModels;

namespace OpenSSC.AppTests;

/// <summary>The Fast Pair pop-up without a mouse.</summary>
[Collection("Headless UI")]
public class NearbyDevicePopupTests
{
    private sealed class Pairing : INearbyDevices
    {
        public TaskCompletionSource<PairingResult> Result { get; } = new();
        public Func<string, Task<bool>>? ConfirmPin { get; private set; }

        public event Action<FastPairAdvertisement>? DiscoverableDeviceSeen { add { } remove { } }
        public void StartScanning() { }
        public void StopScanning() { }
        public void Dispose() { }
        public Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken) =>
            Task.FromResult<NearbyDevice?>(null);

        public Task<PairingResult> PairAsync(string id, Func<string, Task<bool>> confirmPin)
        {
            ConfirmPin = confirmPin;
            return Result.Task;
        }
    }

    private static NearbyDeviceViewModel Offer(NearbyDevicePopup popup, Pairing pairing)
    {
        var device = new NearbyDeviceViewModel(new NearbyDevice("id1", "WH-1000XM5", ModelCatalog.Match("WH-1000XM5"), "0A1B2C"), pairing, _ => { });
        popup.Offer(device);
        Dispatcher.UIThread.RunJobs();
        return device;
    }

    private static object? FocusedButton(NearbyDevicePopup popup)
    {
        Dispatcher.UIThread.RunJobs();
        return (popup.FocusManager?.GetFocusedElement() as Button)?.Content;
    }

    /// <summary>What the platform calls when the user closes a window. Avalonia keeps it internal.</summary>
    private static bool IsAltF4Cancelled(Window window)
    {
        var closing = typeof(IWindowImpl).GetProperty("Closing", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        return ((Func<WindowCloseReason, bool>)closing.GetValue(window.PlatformImpl)!)(WindowCloseReason.WindowClosing);
    }

    [Fact]
    public Task ItCanBeUsedWithTheKeyboardOnceTheUserSwitchesToIt() => HeadlessUi.RunAsync(async () =>
    {
        var popup = new NearbyDevicePopup();
        var pairing = new Pairing();
        var device = Offer(popup, pairing);
        Assert.True(popup.IsVisible);
        Assert.False(popup.IsActive); // it doesn't take the focus from what the user is doing

        popup.Activate();
        Assert.Equal("Connect", FocusedButton(popup));
        popup.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Assert.True(device.IsWorking);

        // A key pressed too early must not answer this.
        _ = pairing.ConfirmPin!("123456");
        Assert.Null(FocusedButton(popup));
        Assert.True(device.IsAskingAboutPin);
        device.AnswerPinCommand.Execute(true);

        pairing.Result.SetResult(new PairingResult(true));
        await TestSupport.WaitUntil(() => device.IsDone);
        Assert.Equal("Done", FocusedButton(popup));
        popup.Close();
    });

    [Fact]
    public Task EscapeDismissesIt() => HeadlessUi.RunAsync(async () =>
    {
        var popup = new NearbyDevicePopup();
        Offer(popup, new Pairing());
        popup.Activate();
        Dispatcher.UIThread.RunJobs();
        popup.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await TestSupport.WaitUntil(() => !popup.IsVisible);

        // The same window shows the next offer.
        Offer(popup, new Pairing());
        Assert.True(popup.IsVisible);
        popup.Close();
    });

    [Fact]
    public Task ANumberAskedAboutAfterItWasDismissed_IsAnsweredWithNo() => HeadlessUi.RunAsync(async () =>
    {
        var popup = new NearbyDevicePopup();
        var pairing = new Pairing();
        var device = Offer(popup, pairing);
        device.ConnectCommand.Execute(null);
        device.DismissCommand.Execute(null);

        var answer = pairing.ConfirmPin!("123456");
        await TestSupport.WaitUntil(() => answer.IsCompleted);
        Assert.False(await answer);
        Assert.False(device.IsAskingAboutPin);
        popup.Close();
    });

    [Fact]
    public Task ClosingItLeavesTheWindowUsable() => HeadlessUi.RunAsync(async () =>
    {
        var popup = new NearbyDevicePopup();
        Offer(popup, new Pairing());
        Assert.True(IsAltF4Cancelled(popup));
        await TestSupport.WaitUntil(() => !popup.IsVisible);
        Offer(popup, new Pairing());
        Assert.True(popup.IsVisible);
        popup.Close();
    });
}
