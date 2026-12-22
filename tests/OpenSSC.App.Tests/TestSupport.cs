using OpenSSC.Core.Devices;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;
using OpenSSC.Services;
using OpenSSC.ViewModels;

namespace OpenSSC.AppTests;

/// <summary>Answers every question with a fixed reply, and records what was asked.</summary>
internal sealed class FakeDialogs(bool confirm = true) : IDialogService
{
    public List<string> Asked { get; } = [];

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Cancel", CancellationToken cancellationToken = default)
    {
        Asked.Add(title);
        Messages.Add(message);
        return Task.FromResult(confirm);
    }

    public List<string> Messages { get; } = [];

    public Task InformAsync(string title, string message, CancellationToken cancellationToken = default)
    {
        Asked.Add(title);
        Messages.Add(message);
        return Task.CompletedTask;
    }

    public Task<int?> ChooseAsync(string title, string message, string first, string second, string cancelText = "Cancel", CancellationToken cancellationToken = default)
    {
        Asked.Add(title);
        return Task.FromResult<int?>(confirm ? 0 : null);
    }
}

internal static class TestSupport
{
    public static readonly DeviceConnectionOptions FastConnection = new()
    {
        OpenAttemptDelays = [TimeSpan.Zero],
        ReconnectDelays = [TimeSpan.FromMilliseconds(50)],
        Session = new SessionOptions { SettleDelay = TimeSpan.Zero, ReplyTimeout = TimeSpan.FromMilliseconds(600), AckTimeout = TimeSpan.FromMilliseconds(300) },
    };

    /// <summary>A device view-model on a simulated device, started and waited until its cards are ready.</summary>
    public static async Task<DeviceViewModel> ConnectAsync(SimulatedEndpoint endpoint, IDialogService? dialogs = null)
    {
        var device = new DeviceViewModel(endpoint, new DeviceServices(new AppSettings(), dialogs ?? new FakeDialogs(), () => "3C:22:FB:7E:42:10"), FastConnection);
        device.Start();
        await WaitUntil(() => device.IsConnected && !device.IsLoadingFeatures && device.Sections.Count > 0);
        await Task.Delay(150); // let the last replies arrive
        return device;
    }

    public static async Task WaitUntil(Func<bool> condition, double seconds = 8)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met in time.");
            await Task.Delay(15);
        }
    }
}
