using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;
using OpenSSC.Core.Values;
using OpenSSC.Services;
using OpenSSC.ViewModels.Features;
using OpenSSC.ViewModels.Features.General;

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
    private readonly SynchronizationContext? _uiContext = SynchronizationContext.Current;
    private readonly List<FeatureViewModel> _features = [];
    private readonly Dictionary<FeatureSection, FeatureSectionViewModel> _sectionsByKind = new();
    private CancellationTokenSource? _sessionCts;
    private DeviceSession? _session;

    public DeviceViewModel(IDeviceEndpoint endpoint, DeviceServices services, DeviceConnectionOptions? options = null)
    {
        Endpoint = endpoint;
        _services = services;
        _name = endpoint.Name;
        Battery = new BatteryViewModel(RaiseNotice);
        _connection = new DeviceConnection(endpoint, options);
        _connection.StateChanged += OnConnectionStateChanged;
        _connection.SessionReady += session => _ = OnSessionReadyAsync(session);
        _connection.MessageReceived += OnMessage;
        endpoint.NameChanged += (_, _) => Post(() => Name = endpoint.Name);
    }

    public IDeviceEndpoint Endpoint { get; }
    public string Id => Endpoint.Id;
    public BatteryViewModel Battery { get; }
    public string Glyph => Glyphs.ForCategory(Endpoint.Model?.Category);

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
        ErrorMessage = _connection.ErrorMessage;
        State = state;
        if (previous == ConnectionState.Connected && state == ConnectionState.Disconnected)
            RaiseNotice(new DeviceNotice(NoticeKind.Disconnected, Glyph, Text: "Disconnected"));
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
            _services.LocalAdapterAddress());
        var details = new DeviceDetails(session.ProtocolInfo, _connection.Transport?.Description ?? TransportKind.Rfcomm.ToString(), Endpoint.Address);
        foreach (var feature in FeatureCatalog.Create(context, _services.Settings, details)) AddFeature(feature);
        RefreshSections();

        // Header first, then each card's queries. Replies arrive through OnMessage.
        IsLoadingFeatures = true;
        var firstBattery = new TaskCompletionSource();
        Battery.FirstReading += OnFirstBattery;
        try
        {
            var queries = BatteryViewModel.Queries(context).Concat(HeaderQueries(context)).Concat(_features.SelectMany(f => f.InitialQueries()));
            foreach (var query in queries)
            {
                if (ct.IsCancellationRequested || !session.IsOpen) return;
                await session.SendAsync(query.Table, query.Payload, ct);
            }
        }
        finally
        {
            IsLoadingFeatures = false;
        }

        _ = PollBatteryAsync(session, context, ct);

        // Show the "connected" flyout once the battery level is known, or after a few seconds.
        await Task.WhenAny(firstBattery.Task, Task.Delay(3000, CancellationToken.None));
        Battery.FirstReading -= OnFirstBattery;
        if (ct.IsCancellationRequested || State != ConnectionState.Connected) return;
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
        else if (c.Supports(ControlTable.Table1, 0x13))
        {
            yield return new(ControlTable.Table1, [MessageGroups.Gen1Table1.CodecQuery, 0x00]);
        }
    }

    private async Task PollBatteryAsync(DeviceSession session, FeatureContext context, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(BatteryPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct) && session.IsOpen)
                foreach (var query in BatteryViewModel.Queries(context))
                    await session.SendAsync(query.Table, query.Payload, ct);
        }
        catch (OperationCanceledException) { }
    }

    private void TearDownFeatures()
    {
        _sessionCts?.Cancel();
        _sessionCts = null;
        _session = null;
        foreach (var feature in _features)
        {
            feature.PropertyChanged -= OnFeaturePropertyChanged;
            feature.Dispose();
        }
        _features.Clear();
        _sectionsByKind.Clear();
        Sections.Clear();
        SelectedSection = null;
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

    /// <summary>Shows the tabs that have something to show, keeping the selected tab where possible.</summary>
    private void RefreshSections()
    {
        var visible = _sectionsByKind.Values.Where(s => s.HasVisibleFeatures).OrderBy(s => s.Section).ToList();
        if (visible.SequenceEqual(Sections)) return;
        var selected = SelectedSection;
        Sections.Clear();
        foreach (var section in visible) Sections.Add(section);
        SelectedSection = selected is not null && Sections.Contains(selected) ? selected : Sections.FirstOrDefault();
    }

    // ------------------------------------------------------------------ messages

    private void OnMessage(ProtocolMessage m)
    {
        if (_session is not { } session) return;
        if (Battery.Apply(m, session.Generation)) return;
        if (ApplyHeader(m, session.Generation)) return;
        if (session.Generation == ProtocolGeneration.Gen2 && m.Table == ControlTable.Table1 && m.Id == AlertNotifyId)
        {
            _ = AnswerAlertAsync(session, m);
            return;
        }
        foreach (var feature in _features.ToArray()) feature.Receive(m);
    }

    private bool ApplyHeader(ProtocolMessage m, ProtocolGeneration generation)
    {
        if (m.Table != ControlTable.Table1 || !m.HasBytes(3)) return false;
        if (generation == ProtocolGeneration.Gen2 && m.Id is 0x13 or 0x15)
        {
            if (m.SubFunction == 0x02) Codec = CommonValues.CodecName(m[2]);
            else if (m.SubFunction == 0x03 && m.HasBytes(4)) UpscalingText = m[3] == 0x01 ? CommonValues.UpscalingState(m[3]) : null;
            else return false;
            return true;
        }
        if (generation == ProtocolGeneration.Gen1 && m.Id is MessageGroups.Gen1Table1.CodecReply or MessageGroups.Gen1Table1.CodecNotify)
        {
            Codec = CommonValues.CodecName(m[2]);
            return true;
        }
        return false;
    }

    private const byte AlertNotifyId = MessageGroups.Gen2Table1.Alerts + (byte)Operation.ParameterNotify;
    private const byte AlertAnswerId = MessageGroups.Gen2Table1.Alerts + (byte)Operation.ParameterSet;

    /// <summary>
    /// The device asks the host to confirm something (spec §4.9 "alerts"), for example before a
    /// multipoint change. The message types are not catalogued, so the question is generic.
    /// </summary>
    private async Task AnswerAlertAsync(DeviceSession session, ProtocolMessage m)
    {
        if (!m.HasBytes(3)) return;
        byte kind = m[1], type = m[2];
        Log.Info($"[{Name}] device asks for confirmation: {Convert.ToHexString(m.Payload)}");
        byte answer;
        if (kind == 0x02)
        {
            int? side = await _services.Dialogs.ChooseAsync(Name, $"{Name} needs you to choose a side to continue.", "Left", "Right");
            if (side is null) return;
            answer = side == 0 ? (byte)0x01 : (byte)0x02;
        }
        else
        {
            bool ok = await _services.Dialogs.ConfirmAsync(Name,
                $"{Name} is asking you to confirm a change (request 0x{type:X2}). Continue?", "Continue", "Not now");
            answer = ok ? (byte)0x01 : (byte)0x00;
        }
        await session.SendAsync(ControlTable.Table1, [AlertAnswerId, kind, type, answer]);
    }

    private void RaiseNotice(DeviceNotice notice) => Notice?.Invoke(this, notice);

    /// <summary>Runs <paramref name="action"/> on the UI thread (endpoint events arrive on Bluetooth threads).</summary>
    private void Post(Action action)
    {
        if (_uiContext is { } context) context.Post(_ => action(), null);
        else action();
    }

    public async ValueTask DisposeAsync()
    {
        TearDownFeatures();
        await _connection.DisposeAsync();
    }
}
