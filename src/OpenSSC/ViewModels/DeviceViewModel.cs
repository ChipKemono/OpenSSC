using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Messages;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;
using OpenSSC.Core.Values;
using OpenSSC.Services;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.General;
using OpenSSC.ViewModels.Features.MusicCentre;

namespace OpenSSC.ViewModels;

/// <summary>Services a device page needs from the app.</summary>
public sealed record DeviceServices(AppSettings Settings, IDialogService Dialogs, Func<string?> LocalAdapterAddress);

/// <summary>
/// One paired device: its list entry, its page header, and the feature cards built from its
/// capabilities. The <see cref="DeviceConnection"/> underneath keeps the control channel open;
/// this view-model turns its session into cards and routes every message to them.
/// Lives on the UI thread.
/// </summary>
public sealed partial class DeviceViewModel : ObservableObject, IAsyncDisposable
{
    private static readonly TimeSpan BatteryPollInterval = TimeSpan.FromSeconds(60);
    private readonly DeviceConnection _connection;
    private readonly DeviceServices _services;
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _uiContext = SynchronizationContext.Current;
    private readonly List<FeatureViewModel> _features = [];
    private readonly Dictionary<FeatureSection, FeatureSectionViewModel> _sectionsByKind = new();
    private CancellationTokenSource? _sessionCts;
    private DeviceSession? _session;
    private MusicCentreSession? _musicCentre;

    /// <summary>
    /// The user has been told that the device is connected, and not yet that it has gone. The control
    /// channel can come and go in between, when a phone app takes it for a while; that isn't news.
    /// </summary>
    private bool _isAnnounced;

    /// <summary>The tab the user chose. It comes back after a reconnect.</summary>
    private FeatureSection? _chosenSection;
    private bool _isUpdatingSections;

    public DeviceViewModel(IDeviceEndpoint endpoint, DeviceServices services, DeviceConnectionOptions? options = null)
    {
        Endpoint = endpoint;
        _services = services;
        _time = options?.Session.Time ?? TimeProvider.System;
        _name = endpoint.Name;
        Battery = new BatteryViewModel(RaiseNotice);
        _connection = new DeviceConnection(endpoint, options);
        _connection.StateChanged += OnConnectionStateChanged;
        _connection.ChannelOpened += opened => NeedsQuietRadio = opened.Protocol != ControlProtocol.SoundConnect;
        _connection.SessionReady += session => (session switch
        {
            DeviceSession soundConnect => OnSessionReadyAsync(soundConnect),
            MusicCentreSession musicCentre => OnMusicCentreReadyAsync(musicCentre),
            _ => Task.CompletedTask,
        }).LogFailure($"[{Name}] reading the device's settings");
        _connection.MessageReceived += OnMessage;
        endpoint.NameChanged += OnNameChanged;
    }

    public IDeviceEndpoint Endpoint { get; }
    public string Id => Endpoint.Id;
    public BatteryViewModel Battery { get; }
    public string Glyph => Glyphs.ForCategory(Endpoint.Model?.Category ?? ModelCatalog.GuessFamily(Endpoint.Name));

    /// <summary>
    /// The model, when it adds something to the name: "SRS-ULT70" under "ULT FIELD 7", or the model
    /// under a renamed device. Null when the name already is the model.
    /// </summary>
    public string? ModelText => new[] { ReportedModel, Endpoint.Model?.Model }
        .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m) && !string.Equals(m, Name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Tabs that have at least one visible card, in display order.</summary>
    public ObservableCollection<FeatureSectionViewModel> Sections { get; } = new();

    /// <summary>The cards of the selected tab.</summary>
    public IEnumerable<FeatureViewModel> CurrentFeatures => SelectedSection?.Features ?? Enumerable.Empty<FeatureViewModel>();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ModelText))] private string _name;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CurrentFeatures))] private FeatureSectionViewModel? _selectedSection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected), nameof(IsConnecting), nameof(IsDisconnected), nameof(IsFailed), nameof(StatusText))]
    private ConnectionState _state;

    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ModelText))] private string? _reportedModel;
    [ObservableProperty] private string? _firmwareVersion;
    [ObservableProperty] private string? _codec;
    [ObservableProperty] private string? _upscalingText;
    [ObservableProperty] private bool _isLoadingFeatures;

    /// <summary>
    /// True from when a Music Centre device's channel opens until the device disconnects. An HT-MT300
    /// lost its Bluetooth link within a minute when the PC was also scanning for Fast Pair adverts, so
    /// scanning pauses meanwhile, also between attempts to reconnect.
    /// </summary>
    [ObservableProperty] private bool _needsQuietRadio;

    public bool IsConnected => State == ConnectionState.Connected;
    public bool IsConnecting => State == ConnectionState.Connecting;
    public bool IsDisconnected => State == ConnectionState.Disconnected;
    public bool IsFailed => State == ConnectionState.Failed;

    public string StatusText => State switch
    {
        ConnectionState.Connected => Battery.HasReading ? $"Connected · {Battery.SummaryText}" : "Connected",
        ConnectionState.Connecting => "Connecting…",
        ConnectionState.Failed => "Connected, settings unavailable",
        _ => "Not connected",
    };

    /// <summary>Something worth a flyout. Raised on the UI thread.</summary>
    public event Action<DeviceViewModel, DeviceNotice>? Notice;

    public void Start()
    {
        Battery.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BatteryViewModel.SummaryText)) OnPropertyChanged(nameof(StatusText));
        };
        _connection.Start();
    }

    [RelayCommand]
    private Task Retry() => _connection.RetryNowAsync();

    // ------------------------------------------------------------------ connection lifecycle

    private void OnConnectionStateChanged(ConnectionState previous, ConnectionState state)
    {
        // Clear the cards before announcing the new state, so nothing shows stale controls.
        if (state != ConnectionState.Connected) TearDownFeatures();
        bool hasGone = state == ConnectionState.Disconnected && !Endpoint.IsConnected;
        if (hasGone) NeedsQuietRadio = false;
        ErrorMessage = _connection.ErrorMessage;
        State = state;
        if (hasGone && _isAnnounced)
        {
            _isAnnounced = false;
            RaiseNotice(new DeviceNotice(NoticeKind.Disconnected, Glyph, Text: "Disconnected"));
        }
    }

    private async Task OnSessionReadyAsync(DeviceSession session)
    {
        TearDownFeatures();
        _session = session;
        _sessionCts = new CancellationTokenSource();
        var ct = _sessionCts.Token;
        ReportedModel = session.Identity.ModelName;
        FirmwareVersion = session.Identity.FirmwareVersion;

        var context = new FeatureContext(session, session.Identity, Endpoint.Model, Name, _services.Dialogs, RaiseNotice,
            _services.LocalAdapterAddress(), _time, ct);
        var details = new DeviceDetails(session.ProtocolInfo, _connection.Transport?.Description ?? TransportKind.Rfcomm.ToString(), Endpoint.Address);
        foreach (var feature in FeatureCatalog.Create(context, _services.Settings, details)) AddFeature(feature);
        RefreshSections();

        // Header first, then each card's queries. Replies arrive through OnMessage.
        await LoadAsync(async () =>
        {
            // Listed up front: the cards go away if the session ends meanwhile.
            var queries = BatteryViewModel.Queries(context).Concat(HeaderQueries(context)).Concat(_features.SelectMany(f => f.InitialQueries())).ToArray();
            foreach (var query in queries)
            {
                if (ct.IsCancellationRequested || !session.IsOpen) return;
                await session.SendAsync(query.Table, query.Payload, ct);
            }
        }, ct);

        await PollBatteryAsync(async () =>
        {
            foreach (var query in BatteryViewModel.Queries(context)) await session.SendAsync(query.Table, query.Payload, ct);
        }, ct);
    }

    /// <summary>
    /// Builds the cards of a Music Centre device from the settings it described. Also runs again when
    /// the device starts over and describes itself anew.
    /// </summary>
    private async Task OnMusicCentreReadyAsync(MusicCentreSession session)
    {
        bool isRestart = ReferenceEquals(_musicCentre, session);
        TearDownFeatures();
        _musicCentre = session;
        _sessionCts = new CancellationTokenSource();
        var ct = _sessionCts.Token;
        ReportedModel = session.Identity.ModelName;
        FirmwareVersion = session.Identity.FirmwareVersion;

        var controls = session.Controls;
        var context = new FeatureContext(NoSoundConnectChannel.Instance, session.Identity, Endpoint.Model, Name, _services.Dialogs, RaiseNotice,
            _services.LocalAdapterAddress(), _time, ct);
        var details = new DeviceDetails(null, _connection.Transport?.Description, Endpoint.Address)
        {
            ProtocolName = session.ProtocolDescription,
            SettingCount = controls.Count,
        };
        foreach (var card in DeviceControlGroupViewModel.Create(context, session, controls)) AddFeature(card);
        AddFeature(new DeviceInfoViewModel(context, details));
        RefreshSections();

        if (!isRestart)
        {
            session.ControlChanged += (control, state) => Post(() =>
            {
                if (!ReferenceEquals(_musicCentre, session)) return;
                foreach (var card in _features.OfType<DeviceControlGroupViewModel>()) card.Apply(control, state);
            });
            session.BatteryChanged += battery => Post(() =>
            {
                if (ReferenceEquals(_musicCentre, session)) Battery.Apply(battery);
            });
            session.Restarted += () => Post(() =>
            {
                if (ReferenceEquals(_musicCentre, session)) OnMusicCentreReadyAsync(session).LogFailure($"[{Name}] reading the device's settings again");
            });
        }

        await LoadAsync(async () =>
        {
            await session.RefreshBatteryAsync(ct);
            await session.RefreshAsync(ct);
        }, ct);

        await PollBatteryAsync(() => session.RefreshBatteryAsync(ct), ct);
    }

    /// <summary>Reads the device's state, then shows the "connected" flyout if the user doesn't know yet.</summary>
    private async Task LoadAsync(Func<Task> readState, CancellationToken ct)
    {
        IsLoadingFeatures = true;
        var firstBattery = new TaskCompletionSource();
        Battery.FirstReading += OnFirstBattery;
        try
        {
            try { await readState(); }
            finally
            {
                // After a tear-down, the flag belongs to whatever came next.
                if (!ct.IsCancellationRequested) IsLoadingFeatures = false;
            }

            // Show the "connected" flyout once the battery level is known, or after a few seconds.
            if (!_isAnnounced) await Task.WhenAny(firstBattery.Task, Task.Delay(TimeSpan.FromSeconds(3), _time, ct));
        }
        finally
        {
            Battery.FirstReading -= OnFirstBattery;
        }
        if (_isAnnounced || ct.IsCancellationRequested || State != ConnectionState.Connected) return;
        _isAnnounced = true;
        RaiseNotice(Battery.PrimaryLevel is { } level
            ? new DeviceNotice(NoticeKind.Connected, Glyph, Progress: level, Value: $"{level}%")
            : new DeviceNotice(NoticeKind.Connected, Glyph, Text: "Connected"));

        void OnFirstBattery() => firstBattery.TrySetResult();
    }

    private static IEnumerable<OutgoingMessage> HeaderQueries(FeatureContext c)
    {
        if (c.IsGen2)
        {
            if (c.Supports(ControlTable.Table1, 0x12)) yield return new(ControlTable.Table1, [0x12, 0x02]); // active codec
            if (c.Supports(ControlTable.Table1, 0x13)) yield return new(ControlTable.Table1, [0x12, 0x03]); // upscaling indicator
        }
        else
        {
            if (c.Supports(ControlTable.Table1, 0x13)) yield return new(ControlTable.Table1, [MessageGroups.Gen1Table1.CodecQuery, 0x00]);
            if (c.Supports(ControlTable.Table1, 0x12)) yield return new(ControlTable.Table1, [MessageGroups.Gen1Table1.UpscalingIndicatorQuery, 0x00]);
        }
    }

    private async Task PollBatteryAsync(Func<Task> query, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(BatteryPollInterval, _time);
        try
        {
            while (await timer.WaitForNextTickAsync(ct)) await query();
        }
        catch (OperationCanceledException) { }
    }

    private void TearDownFeatures()
    {
        _sessionCts?.Cancel();
        _sessionCts?.Dispose();
        _sessionCts = null;
        _session = null;
        _musicCentre = null;
        IsLoadingFeatures = false;
        foreach (var feature in _features)
        {
            feature.PropertyChanged -= OnFeaturePropertyChanged;
            feature.Dispose();
        }
        _features.Clear();
        _sectionsByKind.Clear();
        UpdateSections([]);
        Battery.Reset();
        Codec = null;
        UpscalingText = null;
    }

    private void AddFeature(FeatureViewModel feature)
    {
        _features.Add(feature);
        if (!_sectionsByKind.TryGetValue(feature.Section, out var section))
            _sectionsByKind[feature.Section] = section = new FeatureSectionViewModel(feature.Section);
        section.Features.Add(feature);
        feature.PropertyChanged += OnFeaturePropertyChanged;
    }

    private void OnFeaturePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FeatureViewModel.IsAvailable)) RefreshSections();
    }

    /// <summary>
    /// Shows the tabs that have something to show. The tab the user chose stays selected, or comes back
    /// as soon as it has something to show; until they choose one, a page that is still loading shows
    /// the first.
    /// </summary>
    private void RefreshSections()
    {
        var visible = _sectionsByKind.Values.Where(s => s.HasVisibleFeatures).OrderBy(s => s.Section).ToList();
        if (!visible.SequenceEqual(Sections)) UpdateSections(visible);
    }

    private void UpdateSections(IReadOnlyList<FeatureSectionViewModel> visible)
    {
        var wanted = _chosenSection ?? (IsLoadingFeatures ? null : SelectedSection?.Section);
        _isUpdatingSections = true;
        try
        {
            Sections.Clear();
            foreach (var section in visible) Sections.Add(section);
            SelectedSection = visible.FirstOrDefault(s => s.Section == wanted) ?? (visible is [var first, ..] ? first : null);
        }
        finally
        {
            _isUpdatingSections = false;
        }
    }

    partial void OnSelectedSectionChanged(FeatureSectionViewModel? value)
    {
        if (!_isUpdatingSections && value is not null) _chosenSection = value.Section;
    }

    // ------------------------------------------------------------------ messages

    private void OnMessage(ProtocolMessage m)
    {
        if (_session is not { } session) return;
        if (Battery.Apply(m, session.Generation)) return;
        if (ApplyHeader(m, session.Generation)) return;
        if (m.Table == ControlTable.Table1 && m.Id == AlertNotifyId)
        {
            AnswerAlertAsync(session, m, _sessionCts?.Token ?? default).LogFailure($"[{Name}] answering a question from the device");
            return;
        }
        foreach (var feature in _features.ToArray()) feature.Receive(m);
    }

    private bool ApplyHeader(ProtocolMessage m, ProtocolGeneration generation)
    {
        if (m.Table != ControlTable.Table1 || !m.HasBytes(3)) return false;
        if (generation == ProtocolGeneration.Gen2 && m.Id is 0x13 or 0x15)
        {
            if (m.SubFunction == 0x02)
            {
                Codec = CommonValues.CodecName(m[2]);
                return true;
            }
            if (m.SubFunction == 0x03 && m.HasBytes(4))
            {
                ApplyUpscaling(m[2], m[3]);
                return false; // the upscaling card also reads it, to name the DSEE version
            }
            return false;
        }
        if (generation == ProtocolGeneration.Gen1 && m.Id is MessageGroups.Gen1Table1.UpscalingIndicatorReply
                or MessageGroups.Gen1Table1.UpscalingIndicatorNotify && m.HasBytes(4))
        {
            ApplyUpscaling(m[2], m[3]);
            return false;
        }
        if (generation == ProtocolGeneration.Gen1 && m.Id is MessageGroups.Gen1Table1.CodecReply or MessageGroups.Gen1Table1.CodecNotify)
        {
            Codec = CommonValues.CodecName(m[2]);
            return true;
        }
        return false;
    }

    /// <summary>Header text while upscaling is working on the current stream, such as "DSEE Extreme active".</summary>
    private void ApplyUpscaling(byte variant, byte state) =>
        UpscalingText = state == 0x01 ? $"{CommonValues.UpscalingName(variant) ?? "Upscaling"} active" : null;

    private const byte AlertNotifyId = MessageGroups.Gen2Table1.Alerts + (byte)Operation.ParameterNotify;
    private const byte AlertAnswerId = MessageGroups.Gen2Table1.Alerts + (byte)Operation.ParameterSet;

    /// <summary>
    /// The device asks the host to confirm something (spec §4.9 "alerts", §6.4), for example before
    /// turning on STAMINA mode or changing multipoint. The device names the question with a
    /// message-type code; known codes are explained in words (<see cref="AlertValues"/>).
    /// Layouts, both generations: <c>[0x99, kind, message type, action type]</c>, answered with
    /// <c>[0x98, kind, message type, answer]</c>. Generation 2 kind 0x02 asks for a side instead.
    /// If the answer is no, the setting that prompted the question is read again, so its control
    /// goes back to what the device kept.
    /// </summary>
    private async Task AnswerAlertAsync(DeviceSession session, ProtocolMessage m, CancellationToken ct)
    {
        if (!m.HasBytes(3)) return;
        bool gen2 = session.Generation == ProtocolGeneration.Gen2;
        byte kind = m[1], type = m[2];
        byte actionType = m.ByteAt(3) ?? 0x01;
        Log.Info($"[{Name}] device asks for confirmation: kind 0x{kind:X2}, message 0x{type:X2}, action 0x{actionType:X2}");
        var askedBy = _features.Where(f => f.WroteRecently).ToList();

        byte answer;
        if (gen2 && kind == 0x02)
        {
            int? side = await _services.Dialogs.ChooseAsync(Name, $"{Name} needs you to choose a side to continue.", "Left", "Right", cancellationToken: ct);
            answer = side switch { 0 => 0x01, 1 => 0x02, _ => AlertValues.Negative };
        }
        else
        {
            var text = AlertValues.Describe(gen2, type);
            if (actionType == AlertValues.ConfirmationOnly)
            {
                await _services.Dialogs.InformAsync(text?.Title ?? Name,
                    text?.Message ?? $"{Name} sent a notice that OpenSSC doesn't recognise. The log has its number.", ct);
                answer = AlertValues.Positive;
            }
            else
            {
                bool ok = text is null
                    ? await _services.Dialogs.ConfirmAsync(Name,
                        $"{Name} is asking you to confirm {(askedBy is [var card] ? $"a change, probably to \"{card.Title}\"" : "a change")}. " +
                        "OpenSSC doesn't recognise the question. If you aren't sure, choose Not now.",
                        "Continue", "Not now", ct)
                    : await _services.Dialogs.ConfirmAsync(text.Title, text.Message, text.ConfirmText, text.CancelText, ct);
                answer = ok ? AlertValues.Positive : AlertValues.Negative;
            }
        }
        if (ct.IsCancellationRequested || !session.IsOpen) return; // the question closed by itself
        await session.SendAsync(ControlTable.Table1, [AlertAnswerId, kind, type, answer], ct);

        if (answer == AlertValues.Negative)
            foreach (var feature in askedBy)
                foreach (var query in feature.InitialQueries())
                    await session.SendAsync(query.Table, query.Payload, ct);
    }

    private void RaiseNotice(DeviceNotice notice) => Notice?.Invoke(this, notice);

    private void OnNameChanged(object? sender, EventArgs e) => Post(() => Name = Endpoint.Name);

    /// <summary>Runs <paramref name="action"/> on the UI thread (endpoint events arrive on Bluetooth threads).</summary>
    private void Post(Action action)
    {
        if (_uiContext is { } context) context.Post(_ => action(), null);
        else action();
    }

    public async ValueTask DisposeAsync()
    {
        Endpoint.NameChanged -= OnNameChanged;
        TearDownFeatures();
        await _connection.DisposeAsync();
    }
}
