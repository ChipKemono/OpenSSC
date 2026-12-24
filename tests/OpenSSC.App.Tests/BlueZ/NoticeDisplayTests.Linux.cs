using System.Threading.Channels;
using OpenSSC.Core.Catalog;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using Tmds.DBus.Protocol;

namespace OpenSSC.AppTests.BlueZ;

/// <summary>Notices as desktop notifications, against a notification service of our own on a private bus.</summary>
public sealed class NoticeDisplayTests : IAsyncLifetime
{
    private static readonly DeviceNotice Connected = new(NoticeKind.Connected, "", Progress: 80, Value: "80%");
    private static readonly DeviceNotice Ambient = new(NoticeKind.ModeChanged, "", Text: "Ambient sound");
    private static readonly DeviceNotice Low = new(NoticeKind.LowBattery, "", Text: "Low battery", Value: "18%");

    private readonly PrivateBus _daemon = new();
    private readonly Channel<bool> _opened = Channel.CreateUnbounded<bool>();
    private FakeNotifications _service = null!;
    private NoticeDisplay _display = null!;

    public async ValueTask InitializeAsync()
    {
        _service = await FakeNotifications.StartAsync(_daemon.Address);
        _display = new NoticeDisplay(() => _opened.Writer.TryWrite(true), _daemon.Address);
    }

    public ValueTask DisposeAsync()
    {
        _display.Dispose();
        _service.Dispose();
        _daemon.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(NoticeKind.Connected, null, "80%", "Connected · 80%")]
    [InlineData(NoticeKind.Connected, "Connected", null, "Connected")]
    [InlineData(NoticeKind.Charging, null, "40%", "Charging · 40%")]
    [InlineData(NoticeKind.LowBattery, "Low battery", "18%", "Low battery · 18%")]
    [InlineData(NoticeKind.ModeChanged, "ULT 1 · Deep bass", null, "ULT 1 · Deep bass")]
    public void Every_kind_says_what_happened(NoticeKind kind, string? text, string? value, string expected) =>
        Assert.Equal(expected, NoticeDisplay.Describe(new DeviceNotice(kind, "", Text: text, Value: value)));

    [Fact]
    public async Task A_notification_names_the_device()
    {
        _display.Show(Connected, "ULT FIELD 7", DeviceCategory.PartySpeaker, isOnly: true);
        var shown = await _service.NextAsync();
        Assert.Equal(("ULT FIELD 7", "Connected · 80%", "audio-speakers-symbolic"), (shown.Title, shown.Body, shown.Icon));
        Assert.Equal(["default", "Open OpenSSC"], shown.Actions);
    }

    [Fact]
    public async Task A_new_notice_takes_the_place_of_the_last_one_about_the_same_device()
    {
        _display.Show(Connected, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        _display.Show(Ambient, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        _display.Show(Connected, "ULT FIELD 7", DeviceCategory.PartySpeaker, isOnly: false);
        var first = await _service.NextAsync();
        Assert.Equal(0u, first.Replaces);
        Assert.Equal(first.Id, (await _service.NextAsync()).Replaces);
        Assert.Equal(0u, (await _service.NextAsync()).Replaces);
    }

    [Fact]
    public async Task A_battery_warning_is_kept()
    {
        _display.Show(Low, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        _display.Show(Ambient, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        var warning = await _service.NextAsync();
        var mode = await _service.NextAsync();
        Assert.False(warning.IsTransient);
        Assert.True(mode.IsTransient);
        Assert.Equal(0u, mode.Replaces);
    }

    [Fact]
    public async Task A_closed_notification_is_not_replaced()
    {
        _display.Show(Connected, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        var first = await _service.NextAsync();
        _service.Close(first.Id);
        // Signals arrive in order, so once this click has come through, the closing has too.
        _service.Click(first.Id);
        await OpenedAsync();
        _display.Show(Ambient, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        Assert.Equal(0u, (await _service.NextAsync()).Replaces);
    }

    [Fact]
    public async Task Only_a_click_on_our_own_notification_opens_the_window()
    {
        _display.Show(Connected, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        var shown = await _service.NextAsync();
        _service.Click(shown.Id + 100);
        _service.Click(shown.Id);
        await OpenedAsync();
        Assert.False(_opened.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Names_are_not_read_as_markup()
    {
        _display.Show(Ambient with { Text = "Bass & <b>treble</b>" }, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        Assert.Equal("Bass &amp; &lt;b&gt;treble&lt;/b&gt;", (await _service.NextAsync()).Body);
    }

    [Fact]
    public async Task It_works_again_when_the_service_comes_back()
    {
        _service.Dispose();
        _display.Show(Connected, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        _service = await FakeNotifications.StartAsync(_daemon.Address);
        _display.Show(Ambient, "WH-1000XM4", DeviceCategory.OverEar, isOnly: true);
        Assert.Equal("Ambient sound", (await _service.NextAsync()).Body);
    }

    private async Task OpenedAsync() =>
        await _opened.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    private sealed record Shown(uint Id, uint Replaces, string Icon, string Title, string Body, string[] Actions, bool IsTransient);

    private sealed class FakeNotifications(string address) : IPathMethodHandler, IDisposable
    {
        private const string Service = "org.freedesktop.Notifications";
        private readonly DBusConnection _connection = new(address);
        private readonly Channel<Shown> _shown = Channel.CreateUnbounded<Shown>();
        private uint _last;

        public string Path => "/org/freedesktop/Notifications";
        public bool HandlesChildPaths => false;

        public static async Task<FakeNotifications> StartAsync(string address)
        {
            var service = new FakeNotifications(address);
            await service._connection.ConnectAsync();
            service._connection.AddMethodHandler(service);
            await service._connection.RequestNameAsync(Service);
            return service;
        }

        public Task<Shown> NextAsync() =>
            _shown.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        public void Close(uint id) => Send("NotificationClosed", "uu", id, (ref MessageWriter w) => w.WriteUInt32(1));

        public void Click(uint id) => Send("ActionInvoked", "us", id, (ref MessageWriter w) => w.WriteString("default"));

        private delegate void Rest(ref MessageWriter writer);

        private void Send(string signal, string signature, uint id, Rest rest)
        {
            var writer = _connection.GetMessageWriter();
            writer.WriteSignalHeader(null, Path, Service, signal, signature);
            writer.WriteUInt32(id);
            rest(ref writer);
            _connection.TrySendMessage(writer.CreateMessage());
            writer.Dispose();
        }

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.MemberAsString == "GetCapabilities")
            {
                using var writer = context.CreateReplyWriter("as");
                writer.WriteArray(new[] { "body", "body-markup", "actions" });
                context.Reply(writer.CreateMessage());
            }
            else if (context.Request.MemberAsString == "Notify")
            {
                var reader = context.Request.GetBodyReader();
                reader.ReadString();
                uint replaces = reader.ReadUInt32();
                string icon = reader.ReadString(), title = reader.ReadString(), body = reader.ReadString();
                string[] actions = reader.ReadArrayOfString();
                var hints = reader.ReadDictionaryOfStringToVariantValue();
                uint id = replaces != 0 ? replaces : ++_last;
                using var writer = context.CreateReplyWriter("u");
                writer.WriteUInt32(id);
                context.Reply(writer.CreateMessage());
                _shown.Writer.TryWrite(new(id, replaces, icon, title, body, actions, hints["transient"].GetBool()));
            }
            return ValueTask.CompletedTask;
        }

        public void Dispose() => _connection.Dispose();
    }
}
