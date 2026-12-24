using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;
using OpenSSC.Services;

namespace OpenSSC.ViewModels.Features.Connections;

/// <summary>
/// The device's own list of paired phones and computers, with connect, disconnect, unpair and
/// "play here" (spec §4.9 connected-device management; confirmed on a ULT FIELD 7). This is the
/// device's multipoint list, not Windows' list of paired devices.
/// </summary>
public sealed partial class PairedHostsViewModel : FeatureViewModel
{
    private static readonly TimeSpan ResultTimeout = TimeSpan.FromSeconds(15);
    private readonly byte _listSub;
    private readonly bool _canPlayHere;
    private int _maxConnected = 2;

    public PairedHostsViewModel(FeatureContext context)
        : base(context, FeatureSection.Connections, "Paired devices", Glyphs.Devices)
    {
        Description = "Waiting for the device list";
        _listSub = context.Capabilities.HasAny(ControlTable.Table2, 0x32, 0x33) ? HostListCodec.ListWithClass : HostListCodec.PlainList;
        _canPlayHere = context.IsGen2 && context.Capabilities.Has(ControlTable.Table2, 0x31);
        IsExperimental = !context.IsGen2 || _listSub == HostListCodec.PlainList;
    }

    public static bool AppliesTo(FeatureContext c) =>
        c.IsGen2 ? c.Supports(ControlTable.Table2, 0x30, 0x32, 0x33) : c.Supports(ControlTable.Table1, 0x38);

    public ObservableCollection<PairedHostViewModel> Hosts { get; } = new();

    [ObservableProperty] private string? _message;

    private SettingAddress ListAddress => HostListCodec.Address(_listSub);

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(ControlTable.Table2, ListAddress.Build(Operation.CapabilityQuery));
        yield return new(ControlTable.Table2, ListAddress.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (HostListCodec.DecodeCapability(message) is { } limits && message.SubFunction == _listSub)
        {
            _maxConnected = Math.Max(1, limits.MaxConnected);
            UpdateSummary();
        }
        else if (HostListCodec.DecodeList(message) is { } list)
        {
            Apply(list);
        }
    }

    private void Apply(HostList list)
    {
        // Update rows in place so their busy state survives refreshes.
        for (int k = Hosts.Count - 1; k >= 0; k--)
            if (list.Hosts.All(h => h.Address != Hosts[k].Address)) Hosts.RemoveAt(k);

        for (int k = 0; k < list.Hosts.Count; k++)
        {
            var entry = list.Hosts[k];
            var row = Hosts.FirstOrDefault(h => h.Address == entry.Address);
            if (row is null)
            {
                row = new PairedHostViewModel(entry.Address, ActAsync, _canPlayHere ? PlayHereAsync : null);
                Hosts.Insert(Math.Min(k, Hosts.Count), row);
            }
            else if (Hosts.IndexOf(row) is var at && at != k)
            {
                Hosts.Move(at, Math.Min(k, Hosts.Count - 1));
            }
            row.Name = entry.Name;
            row.ClassOfDevice = entry.ClassOfDevice;
            row.Slot = entry.Slot;
            row.IsPlaying = entry.Slot != 0 && entry.Slot == list.PlaybackSlot;
            row.IsThisPc = string.Equals(entry.Address, Context.LocalAdapterAddress, StringComparison.OrdinalIgnoreCase);
        }
        UpdateSummary();
        IsAvailable = true;
    }

    private void UpdateSummary()
    {
        int connected = Hosts.Count(h => h.IsConnected);
        Description = $"{connected} of {_maxConnected} connected · {Hosts.Count} paired";
    }

    private async Task ActAsync(PairedHostViewModel host, HostAction action)
    {
        if (Question(host, action) is { } question &&
            !await Context.Dialogs.ConfirmAsync(question.Title, question.Message, action.ToString(), cancellationToken: Context.SessionEnded))
            return;

        Log.Info($"[{Context.DeviceName}] {action} {host.Address}");
        var result = await RunAsync(host, HostListCodec.Act(_listSub, action, host.Address),
            r => r.SubFunction == _listSub && r.Action == action && !ConnectionValues.IsInProgress(r.Result));
        Message = result switch
        {
            null => $"{host.DisplayName}: no answer from {Context.DeviceName}",
            { } r when ConnectionValues.IsSuccess(r.Result) => null,
            { } r => $"{host.DisplayName}: {ConnectionValues.HostResultText(r.Result)}",
        };
    }

    /// <summary>What to ask before an action. Disconnecting another device is easily undone, so that isn't asked.</summary>
    private (string Title, string Message)? Question(PairedHostViewModel host, HostAction action) => (action, host.IsThisPc) switch
    {
        (HostAction.Unpair, true) => ("Unpair this PC?",
            $"{Context.DeviceName} will forget this PC and disconnect, and OpenSSC can't reach it any more. To use them together again, " +
            $"remove {Context.DeviceName} in {PlatformText.BluetoothSettings}, put it in pairing mode and pair it again."),
        (HostAction.Unpair, false) => ($"Unpair {host.DisplayName}?",
            $"{Context.DeviceName} will forget this device. To use them together again, put {Context.DeviceName} in pairing mode and pair from the other device."),
        (HostAction.Disconnect, true) => ("Disconnect this PC?",
            $"Sound from this PC stops playing on {Context.DeviceName}, and OpenSSC can't change its settings until it is connected again."),
        _ => null,
    };

    private async Task PlayHereAsync(PairedHostViewModel host)
    {
        var result = await RunAsync(host, HostListCodec.PlayHere(host.Address),
            r => r.SubFunction == HostListCodec.SourceSwitching);
        Message = result switch
        {
            null => $"No answer from {Context.DeviceName}",
            { Result: 0x00 } => null,
            { } r => ConnectionValues.SourceSwitchResultText(r.Result),
        };
    }

    /// <summary>Sends a request and waits for its final result notification, then refreshes the list.</summary>
    private async Task<HostActionResult?> RunAsync(PairedHostViewModel host, byte[] request, Func<HostActionResult, bool> isFinal)
    {
        Message = null;
        host.IsBusy = true;
        try
        {
            var reply = await Context.Channel.RequestAsync(ControlTable.Table2, request, message =>
                HostListCodec.DecodeResult(message) is { } r && isFinal(r) &&
                (r.Address is null || string.Equals(r.Address, host.Address, StringComparison.OrdinalIgnoreCase)), ResultTimeout);
            return reply is null ? null : HostListCodec.DecodeResult(reply);
        }
        finally
        {
            host.IsBusy = false;
            await Context.Channel.SendAsync(ControlTable.Table2, ListAddress.Build(Operation.ParameterQuery));
        }
    }
}
