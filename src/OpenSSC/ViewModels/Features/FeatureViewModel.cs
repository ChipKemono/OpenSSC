using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Messages;

namespace OpenSSC.ViewModels.Features;

/// <summary>A message a feature sends when the session starts.</summary>
public readonly record struct OutgoingMessage(ControlTable Table, byte[] Payload);

/// <summary>
/// Base class for one card on a device page. A feature reads its state from the messages the
/// device sends (<see cref="Receive"/>) and writes changes back through the session.
/// <para>
/// A feature stays hidden until the device has answered its query (<see cref="IsAvailable"/>), so a
/// control is never shown for a setting the device does not actually report. While the feature is
/// applying device state, property-change hooks must not echo writes back:
/// check <see cref="IsApplyingDeviceState"/>.
/// </para>
/// </summary>
public abstract partial class FeatureViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan EchoWindow = TimeSpan.FromSeconds(2.5);
    private int _applyDepth;
    private DateTime _lastWrite = DateTime.MinValue;

    protected FeatureViewModel(FeatureContext context, FeatureSection section, string title, string glyph)
    {
        Context = context;
        Section = section;
        Title = title;
        Glyph = glyph;
    }

    protected FeatureContext Context { get; }

    public FeatureSection Section { get; }
    public string Title { get; protected set; }
    public string Glyph { get; }

    /// <summary>
    /// True for controls whose message layout follows the published protocol description but has
    /// not been confirmed on hardware. The card shows an "Experimental" badge.
    /// </summary>
    [ObservableProperty] private bool _isExperimental;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DisplayDescription))] private string? _description;

    /// <summary>The device has reported this setting; the card is shown.</summary>
    [ObservableProperty] private bool _isAvailable;

    /// <summary>False while the device says the setting can't be used (during a call, for example).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsUnavailableNow), nameof(DisplayDescription))] private bool _isEnabled = true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DisplayDescription))] private string? _unavailableReason;

    public bool IsUnavailableNow => !IsEnabled;

    /// <summary>The description, or why the setting is unavailable right now.</summary>
    public string? DisplayDescription => !IsEnabled && UnavailableReason is not null ? UnavailableReason : Description;

    /// <summary>Queries to send when the session starts. Replies arrive through <see cref="Receive"/>.</summary>
    public abstract IEnumerable<OutgoingMessage> InitialQueries();

    /// <summary>Called on the UI thread for every message from the device.</summary>
    public void Receive(ProtocolMessage message)
    {
        _applyDepth++;
        try { OnMessage(message); }
        catch (Exception ex) { Log.Error($"[{Context.DeviceName}] {GetType().Name} failed on {message}", ex); }
        finally { _applyDepth--; }
    }

    protected abstract void OnMessage(ProtocolMessage message);

    /// <summary>True while device data is being applied; setters must not write back.</summary>
    protected bool IsApplyingDeviceState => _applyDepth > 0;

    /// <summary>Applies a local change without it being treated as a user edit.</summary>
    protected void ApplySilently(Action change)
    {
        _applyDepth++;
        try { change(); }
        finally { _applyDepth--; }
    }

    protected void Send(ControlTable table, byte[] payload)
    {
        MarkWrite();
        _ = SendAndLogAsync(table, payload);
    }

    protected async Task<bool> SendAsync(ControlTable table, byte[] payload)
    {
        MarkWrite();
        return await SendAndLogAsync(table, payload);
    }

    private async Task<bool> SendAndLogAsync(ControlTable table, byte[] payload)
    {
        bool ok = await Context.Channel.SendAsync(table, payload);
        if (!ok) Log.Warn($"[{Context.DeviceName}] {Title}: device did not acknowledge {Convert.ToHexString(payload)}");
        return ok;
    }

    /// <summary>Records that we just changed this setting, so the device's echo doesn't raise a flyout.</summary>
    protected void MarkWrite() => _lastWrite = DateTime.UtcNow;

    protected bool IsEchoOfOwnWrite => DateTime.UtcNow - _lastWrite < EchoWindow;

    /// <summary>True for a few seconds after this card changed a setting (used to tell which card a device question is about).</summary>
    public bool WroteRecently => IsEchoOfOwnWrite;

    /// <summary>Raises a "changed on the device" flyout, unless this is the echo of our own change.</summary>
    protected void RaiseModeChanged(string glyph, string text)
    {
        if (!IsEchoOfOwnWrite) Context.RaiseNotice(new DeviceNotice(NoticeKind.ModeChanged, glyph, Text: text));
    }

    /// <summary>Applies a generation-2 availability byte from a status reply or notification.</summary>
    protected void ApplyAvailability(byte value, string? reason = null)
    {
        IsEnabled = value == 0x00;
        UnavailableReason = IsEnabled ? null : reason ?? "Not available right now";
    }

    public virtual void Dispose() { }
}
