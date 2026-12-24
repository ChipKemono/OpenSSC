using OpenSSC.Core.Catalog;

namespace OpenSSC.Bluetooth.FastPair;

/// <summary>An unpaired Sony device found nearby, ready to pair through the system.</summary>
public sealed record NearbyDevice(string Id, string Name, ModelInfo? Model, string? FastPairModelId);
