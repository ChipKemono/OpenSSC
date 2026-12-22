using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Avalonia.VisualTree;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Simulation;
using OpenSSC.Services;
using OpenSSC.Testing;
using OpenSSC.ViewModels.Features.Connections;
using OpenSSC.ViewModels.Features.Generic;
using static OpenSSC.AppTests.TestSupport;

namespace OpenSSC.AppTests;

/// <summary>Questions a device asks, and questions OpenSSC asks before it acts.</summary>
public class DeviceQuestionTests
{
    /// <summary>Leaves every question open until its token is cancelled.</summary>
    private sealed class OpenDialogs : IDialogService
    {
        public List<string> Messages { get; } = [];
        public int Closed { get; private set; }

        private async Task WaitAsync(string message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            var closed = new TaskCompletionSource();
            using var registration = cancellationToken.Register(closed.SetResult);
            await closed.Task;
            Closed++;
        }

        public async Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText, CancellationToken cancellationToken)
        {
            await WaitAsync(message, cancellationToken);
            return false;
        }

        public Task InformAsync(string title, string message, CancellationToken cancellationToken) => WaitAsync(message, cancellationToken);

        public async Task<int?> ChooseAsync(string title, string message, string first, string second, string cancelText, CancellationToken cancellationToken)
        {
            await WaitAsync(message, cancellationToken);
            return null;
        }
    }

    private static SimulatedEndpoint Speaker() => new("ULT FIELD 7", SimulatedProfiles.SpeakerGen2("ULT FIELD 7"));

    private static int Answers(SimulatedDevice device)
    {
        lock (device.Received) return device.Received.Count(m => m.Table == ControlTable.Table1 && m.Payload[0] == 0x98);
    }

    [Theory]
    [InlineData(0x01, 0x01)] // yes or no
    [InlineData(0x01, 0x00)] // a notice
    [InlineData(0x02, 0x01)] // left or right
    public Task QuestionClosesUnansweredWhenTheDeviceGoes(byte kind, byte actionType) => SingleThreadContext.RunAsync(async () =>
    {
        var dialogs = new OpenDialogs();
        var endpoint = Speaker();
        var device = await ConnectAsync(endpoint, dialogs);

        endpoint.Device.Notify(ControlTable.Table1, 0x99, kind, 0x07, actionType);
        await WaitUntil(() => dialogs.Messages.Count == 1);
        endpoint.SetConnected(false);

        await WaitUntil(() => dialogs.Closed == 1);
        endpoint.SetConnected(true);
        await WaitUntil(() => device.IsConnected && !device.IsLoadingFeatures);
        Assert.Equal(0, Answers(endpoint.Device)); // nobody answered, so nothing was said in their name
        await device.DisposeAsync();
    });

    [Fact]
    public Task UnknownQuestionNamesTheSettingThatProbablyCausedIt() => SingleThreadContext.RunAsync(async () =>
    {
        var dialogs = new FakeDialogs(confirm: false);
        var endpoint = Speaker();
        var device = await ConnectAsync(endpoint, dialogs);

        endpoint.Device.Notify(ControlTable.Table1, 0x99, 0x01, 0xEE, 0x01);
        await WaitUntil(() => dialogs.Messages.Count == 1);
        Assert.Contains("confirm a change.", dialogs.Messages[0]);

        var input = device.Sections.SelectMany(s => s.Features).OfType<ChoiceSettingViewModel>().Single(c => c.Title == "Input");
        input.Selected = input.Options[1];
        endpoint.Device.Notify(ControlTable.Table1, 0x99, 0x01, 0xEE, 0x01);
        await WaitUntil(() => dialogs.Messages.Count == 2);
        Assert.Contains("probably to \"Input\"", dialogs.Messages[1]);
        Assert.All(dialogs.Messages, m => Assert.DoesNotContain("0x", m));
        await device.DisposeAsync();
    });

    [Fact]
    public Task RemovingThisPcSaysWhatHappens() => SingleThreadContext.RunAsync(async () =>
    {
        var dialogs = new FakeDialogs(confirm: false);
        var endpoint = new SimulatedEndpoint("WH-1000XM5", SimulatedProfiles.OverEarGen2("WH-1000XM5"));
        var device = await ConnectAsync(endpoint, dialogs);
        var hosts = device.Sections.SelectMany(s => s.Features).OfType<PairedHostsViewModel>().Single().Hosts;
        var thisPc = hosts.Single(h => h.IsThisPc);
        int before;
        lock (endpoint.Device.Received) before = endpoint.Device.Received.Count;

        await thisPc.DisconnectCommand.ExecuteAsync(null);
        await thisPc.UnpairCommand.ExecuteAsync(null);

        Assert.Equal(["Disconnect this PC?", "Unpair this PC?"], dialogs.Asked);
        lock (endpoint.Device.Received) Assert.Equal(before, endpoint.Device.Received.Count);

        await hosts.First(h => h is { IsThisPc: false, IsConnected: true }).DisconnectCommand.ExecuteAsync(null);
        Assert.Equal(2, dialogs.Asked.Count); // other devices are disconnected without asking
        await device.DisposeAsync();
    });
}

/// <summary>The real dialogs over a real (headless) window.</summary>
[Collection("Headless UI")]
public class DialogServiceTests
{
    [Fact]
    public async Task QuestionsCloseWithTheirToken_AndAHiddenWindowComesBack()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(async () =>
        {
            var window = new Window { Width = 900, Height = 700, Content = new Panel() };
            var dialogs = new DialogService(() =>
            {
                window.Show();
                return window;
            });
            string?[] Open() => window.GetVisualDescendants().OfType<FAContentDialog>().Select(d => d.Title?.ToString()).ToArray();

            using var first = new CancellationTokenSource();
            using var second = new CancellationTokenSource();
            using var third = new CancellationTokenSource();
            var one = dialogs.ConfirmAsync("One?", "", "Yes", cancellationToken: first.Token);
            await WaitUntil(() => Open() is ["One?"]);

            // Closing the window only hides it, with the question still open.
            window.Hide();
            var two = dialogs.ConfirmAsync("Two?", "", "Yes", cancellationToken: second.Token);
            var three = dialogs.ChooseAsync("Three?", "", "Left", "Right", cancellationToken: third.Token);
            Assert.True(window.IsVisible);

            second.Cancel(); // while it is waiting its turn
            Assert.False(await two);
            first.Cancel();
            Assert.False(await one);
            await WaitUntil(() => Open() is ["Three?"]);
            third.Cancel();
            Assert.Null(await three);
            await WaitUntil(() => Open() is []);
            window.Close();
            return true;
        }, TestContext.Current.CancellationToken);
    }
}
