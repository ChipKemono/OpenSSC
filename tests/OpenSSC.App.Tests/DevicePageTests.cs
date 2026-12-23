using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;
using OpenSSC.Core.Transport;
using OpenSSC.Services;
using OpenSSC.Testing;
using OpenSSC.ViewModels;
using OpenSSC.ViewModels.Features;
using static OpenSSC.AppTests.TestSupport;

namespace OpenSSC.AppTests;

/// <summary>What stays the same on a device's page, and what the user is told, while its connection comes and goes.</summary>
public class DevicePageTests
{
    private static SimulatedEndpoint Headphones(string name = "WH-1000XM5") => new(name, SimulatedProfiles.OverEarGen2(name));

    private static async Task ReconnectAsync(DeviceViewModel device, SimulatedEndpoint endpoint)
    {
        bool dropped = false;
        device.PropertyChanged += (_, _) => dropped |= !device.IsConnected;
        endpoint.Device.CloseChannel();
        await WaitUntil(() => dropped && device.IsConnected && !device.IsLoadingFeatures);
        await Task.Delay(150);
    }

    [Fact]
    public Task PageOpensOnItsFirstTab() => SingleThreadContext.RunAsync(async () =>
    {
        await Task.WhenAll(SimulatedProfiles.DemoEndpoints().Select(async endpoint =>
        {
            endpoint.SetConnected(true);
            var device = await ConnectAsync(endpoint);
            Assert.Same(device.Sections[0], device.SelectedSection);
            await device.DisposeAsync();
        }));
    });

    [Fact]
    public Task ChosenTabComesBackAfterAReconnect() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = Headphones();
        var device = await ConnectAsync(endpoint);
        device.SelectedSection = device.Sections.Single(s => s.Section == FeatureSection.Controls);

        await ReconnectAsync(device, endpoint);

        Assert.Equal(FeatureSection.Controls, device.SelectedSection?.Section);
        await device.DisposeAsync();
    });

    [Fact]
    public Task ConnectedAndDisconnectedAreSaidOnce_HoweverOftenTheChannelDrops() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = Headphones();
        var device = new DeviceViewModel(endpoint, new DeviceServices(new AppSettings(), new FakeDialogs(), () => null), FastConnection);
        var notices = new List<NoticeKind>();
        device.Notice += (_, notice) => notices.Add(notice.Kind);
        device.Start();
        await WaitUntil(() => notices.Count == 1);

        await ReconnectAsync(device, endpoint);
        Assert.Equal([NoticeKind.Connected], notices);

        // The channel closes a moment before Windows reports that the device has gone.
        endpoint.Device.CloseChannel();
        await WaitUntil(() => device.IsFailed);
        endpoint.SetConnected(false);
        await WaitUntil(() => device.IsDisconnected);
        Assert.Equal([NoticeKind.Connected, NoticeKind.Disconnected], notices);

        endpoint.SetConnected(true);
        await WaitUntil(() => notices.Count == 3);
        Assert.Equal(NoticeKind.Connected, notices[^1]);
        await device.DisposeAsync();
    });

    [Fact]
    public Task RetryIsNotADisconnect() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = Headphones();
        var device = await ConnectAsync(endpoint);
        var notices = new List<DeviceNotice>();
        device.Notice += (_, notice) => notices.Add(notice);
        endpoint.Device.CloseChannel();
        await WaitUntil(() => device.IsFailed);

        await device.RetryCommand.ExecuteAsync(null);

        await WaitUntil(() => device.IsConnected && !device.IsLoadingFeatures);
        Assert.Empty(notices);
        await device.DisposeAsync();
    });

    [Fact]
    public Task ScanningStaysPausedWhileAMusicCentreDeviceReconnects() => SingleThreadContext.RunAsync(async () =>
    {
        var endpoint = new SimulatedEndpoint("HT-MT300", SimulatedMusicCentre.TandemSoundbar());
        var states = new List<(bool Quiet, bool Connected)>();
        var device = new DeviceViewModel(endpoint, new DeviceServices(new AppSettings(), new FakeDialogs(), () => null), FastConnection);
        device.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(device.NeedsQuietRadio) or nameof(device.State)) states.Add((device.NeedsQuietRadio, device.IsConnected));
        };
        device.Start();
        await WaitUntil(() => device.IsConnected);
        Assert.Contains((true, false), states); // already during the set-up

        endpoint.Device.CloseChannel();
        await WaitUntil(() => device.IsFailed);
        Assert.True(device.NeedsQuietRadio);

        endpoint.SetConnected(false);
        await WaitUntil(() => device.IsDisconnected);
        Assert.False(device.NeedsQuietRadio);
        await device.DisposeAsync();
    });

    [Fact]
    public Task LosingTheDeviceWhileItsCardsLoad_IsNotAnError() => SingleThreadContext.RunAsync(async () =>
    {
        const string name = "Loading test";
        var log = new ListLog();
        Log.AddSink(log);
        try
        {
            var endpoint = Headphones(name);
            // Anything after set-up is a card's query: the channel closes on the third.
            int queries = 0;
            endpoint.Device.On((device, message) =>
            {
                if (message.Payload[0] is not (0x00 or 0x04 or 0x06) && ++queries == 3) endpoint.SetConnected(false);
                return false;
            });
            var page = new DeviceViewModel(endpoint, new DeviceServices(new AppSettings(), new FakeDialogs(), () => null), FastConnection);
            page.Start();
            await WaitUntil(() => queries >= 3 && page.IsDisconnected);
            await Task.Delay(100);
            Assert.False(page.IsLoadingFeatures);
            await page.DisposeAsync();
            Assert.DoesNotContain(log.Lines, line => line.StartsWith("Error", StringComparison.Ordinal) && line.Contains(name));
        }
        finally
        {
            Log.RemoveSink(log);
        }
    });

    private sealed class ListLog : ILogSink
    {
        private readonly List<string> _lines = [];
        public string[] Lines { get { lock (_lines) return _lines.ToArray(); } }
        public void Write(DateTime time, LogLevel level, string message) { lock (_lines) _lines.Add($"{level} {message}"); }
    }

    [Fact]
    public void EarbudsOutOfRange_HaveNoBatteryLevel_AndStillWarnWhenLow()
    {
        var notices = new List<DeviceNotice>();
        var battery = new BatteryViewModel(notices.Add);
        int first = 0;
        battery.FirstReading += () => first++;
        void Report(params byte[] levels) =>
            Assert.True(battery.Apply(new ProtocolMessage(ControlTable.Table1, [0x25, 0x01, .. levels]), ProtocolGeneration.Gen2));

        Report(50, 0x00, 60, 0x00);
        Assert.Equal(50, battery.PrimaryLevel);

        Report(0, 0x02, 0, 0x02);
        Assert.False(battery.HasReading);
        Assert.Equal("", battery.SummaryText);
        Assert.All(battery.Items, item => Assert.Equal("—", item.Text));

        Report(15, 0x00, 60, 0x00);
        Assert.Equal(15, battery.PrimaryLevel);
        Assert.Equal(NoticeKind.LowBattery, Assert.Single(notices).Kind);
        Assert.Equal(1, first);
    }

    [Fact]
    public void NoticeWithAName_ShowsItInsteadOfTheBar()
    {
        Assert.Equal(("WH-1000XM5", null, "80%"), Parts(new DeviceNotice(NoticeKind.Connected, "", Progress: 80, Value: "80%").Naming("WH-1000XM5")));
        Assert.Equal(("WH-1000XM5 · Disconnected", null, null), Parts(new DeviceNotice(NoticeKind.Disconnected, "", Text: "Disconnected").Naming("WH-1000XM5")));

        static (string?, int?, string?) Parts(DeviceNotice n) => (n.Text, n.Progress, n.Value);
    }

    /// <summary>A device whose channel never finishes closing.</summary>
    private sealed class HangingEndpoint(SimulatedEndpoint device) : IDeviceEndpoint
    {
        public string Id => device.Id;
        public string Name => device.Name;
        public ModelInfo? Model => device.Model;
        public string? Address => device.Address;
        public bool IsConnected => device.IsConnected;
        public event EventHandler? ConnectionChanged { add { } remove { } }
        public event EventHandler? ChannelOffered { add { } remove { } }
        public event EventHandler? NameChanged { add { } remove { } }

        public async Task<OpenedTransport> OpenControlTransportAsync(CancellationToken cancellationToken)
        {
            var opened = await device.OpenControlTransportAsync(cancellationToken);
            return opened with { Transport = new HangingTransport(opened.Transport) };
        }

        private sealed class HangingTransport(IByteTransport inner) : IByteTransport
        {
            public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);
            public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken) => inner.WriteAsync(data, cancellationToken);
            public ValueTask DisposeAsync() => new(new TaskCompletionSource().Task);
        }
    }

    [Fact]
    public Task ADeviceThatHangsWhileExiting_DoesNotKeepTheOthers() => SingleThreadContext.RunAsync(async () =>
    {
        var registry = new DeviceRegistry(new AppSettings(), new FakeDialogs(), demo: true, FastConnection);
        registry.Add(new HangingEndpoint(Headphones()));
        registry.Add(Headphones("WH-1000XM6"));
        var devices = registry.Devices.ToList();
        await WaitUntil(() => devices.All(d => d.IsConnected));

        var exiting = registry.DisposeAsync().AsTask();
        await WaitUntil(() => !devices[1].IsConnected);
        Assert.False(exiting.IsCompleted);
    });

    [Fact]
    public Task FlyoutsNameTheDeviceWhenAnotherIsConnected() => SingleThreadContext.RunAsync(async () =>
    {
        var registry = new DeviceRegistry(new AppSettings(), new FakeDialogs(), demo: true, FastConnection);
        var notices = new List<(DeviceViewModel Device, DeviceNotice Notice)>();
        registry.Notice += (device, notice) => notices.Add((device, notice));
        SimulatedEndpoint first = Headphones(), second = Headphones("WH-1000XM6");

        registry.Add(first);
        await WaitUntil(() => notices.Count == 1);
        Assert.Null(notices[0].Notice.Text); // the only one, so it's clear which

        registry.Add(second);
        await WaitUntil(() => notices.Count == 2);
        Assert.Equal(second.Name, notices[1].Notice.Text);

        second.SetConnected(false);
        await WaitUntil(() => notices.Count == 3);
        Assert.Equal($"{second.Name} · Disconnected", notices[2].Notice.Text);
        await registry.DisposeAsync();
    });
}
