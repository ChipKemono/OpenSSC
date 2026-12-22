using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Services;

namespace OpenSSC.ViewModels.Features;

/// <summary>Everything a feature needs from its device and the app, handed to it when it is created.</summary>
public sealed class FeatureContext(
    IDeviceChannel channel,
    DeviceIdentity identity,
    ModelInfo? model,
    string deviceName,
    IDialogService dialogs,
    Action<DeviceNotice> raiseNotice,
    string? localAdapterAddress,
    TimeProvider? time = null,
    CancellationToken sessionEnded = default)
{
    public IDeviceChannel Channel { get; } = channel;
    public DeviceIdentity Identity { get; } = identity;
    public ModelInfo? Model { get; } = model;
    public string DeviceName { get; } = deviceName;
    public IDialogService Dialogs { get; } = dialogs;
    public string? LocalAdapterAddress { get; } = localAdapterAddress;

    /// <summary>The clock for delays, such as waiting for a slider to stop moving.</summary>
    public TimeProvider Time { get; } = time ?? TimeProvider.System;

    /// <summary>Cancelled when the device disconnects; closes a question that is still open.</summary>
    public CancellationToken SessionEnded { get; } = sessionEnded;

    public ProtocolGeneration Generation => Channel.Generation;
    public CapabilitySet Capabilities => Channel.Capabilities;
    public bool IsGen2 => Generation == ProtocolGeneration.Gen2;
    public bool IsSpeaker => Model?.IsSpeaker ?? false;

    public void RaiseNotice(DeviceNotice notice) => raiseNotice(notice);

    /// <summary>
    /// True when the device declared any of <paramref name="ids"/> in <paramref name="table"/>, or
    /// declared nothing at all (then the features that use this ask anyway, and show themselves only if the
    /// device answers).
    /// </summary>
    public bool Supports(ControlTable table, params ReadOnlySpan<byte> ids) =>
        !Capabilities.IsKnown || Capabilities.HasAny(table, ids);

    /// <summary>The first of <paramref name="ids"/> the device declared, in the order given.</summary>
    public byte? FirstSupported(ControlTable table, params ReadOnlySpan<byte> ids)
    {
        foreach (var id in ids)
            if (Capabilities.Has(table, id)) return id;
        return null;
    }
}
