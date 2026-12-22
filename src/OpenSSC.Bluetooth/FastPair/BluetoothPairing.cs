using OpenSSC.Core.Diagnostics;
using Windows.Devices.Enumeration;

namespace OpenSSC.Bluetooth.FastPair;

/// <summary>Pairs a device through Windows, the way the Settings app would, without asking for a PIN.</summary>
public static class BluetoothPairing
{
    /// <summary>Legacy Sony devices that ask for a PIN use 0000.</summary>
    private const string LegacyPin = "0000";

    public static async Task<bool> PairAsync(string deviceId)
    {
        var info = await DeviceInformation.CreateFromIdAsync(deviceId);
        if (info.Pairing.IsPaired) return true;

        var custom = info.Pairing.Custom;
        void OnRequested(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs e)
        {
            if (e.PairingKind == DevicePairingKinds.ProvidePin) e.Accept(LegacyPin);
            else e.Accept();
        }

        custom.PairingRequested += OnRequested;
        try
        {
            var result = await custom.PairAsync(
                DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch | DevicePairingKinds.ProvidePin);
            Log.Info($"Pairing {info.Name}: {result.Status}");
            return result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired;
        }
        finally
        {
            custom.PairingRequested -= OnRequested;
        }
    }
}
