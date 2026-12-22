using OpenSSC.Core.Diagnostics;
using Windows.Devices.Enumeration;

namespace OpenSSC.Bluetooth.FastPair;

/// <summary>Pairs a device through Windows, the way the Settings app would.</summary>
public static class BluetoothPairing
{
    /// <summary>Legacy Sony devices that ask for a PIN use 0000.</summary>
    private const string LegacyPin = "0000";

    public static async Task<PairingResult> PairAsync(string deviceId, Func<string, Task<bool>> confirmPin)
    {
        var info = await DeviceInformation.CreateFromIdAsync(deviceId);
        if (info.Pairing.IsPaired) return new PairingResult(true);

        var custom = info.Pairing.Custom;
        async void OnRequested(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs e)
        {
            if (e.PairingKind == DevicePairingKinds.ProvidePin)
            {
                e.Accept(LegacyPin);
                return;
            }
            if (e.PairingKind != DevicePairingKinds.ConfirmPinMatch)
            {
                e.Accept();
                return;
            }
            // Not accepting is how to say no.
            var deferral = e.GetDeferral();
            try
            {
                if (await confirmPin(e.Pin)) e.Accept();
            }
            catch (Exception ex) { Log.Error("Asking about the pairing number", ex); }
            finally { deferral.Complete(); }
        }

        custom.PairingRequested += OnRequested;
        try
        {
            var result = await custom.PairAsync(
                DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch | DevicePairingKinds.ProvidePin);
            Log.Info($"Pairing {info.Name}: {result.Status}");
            return result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired
                ? new PairingResult(true)
                : new PairingResult(false, Describe(result.Status));
        }
        finally
        {
            custom.PairingRequested -= OnRequested;
        }
    }

    private static string Describe(DevicePairingResultStatus status) => status switch
    {
        DevicePairingResultStatus.NotReadyToPair or DevicePairingResultStatus.ConnectionRejected =>
            "The device didn't accept. Make sure it is still in pairing mode.",
        DevicePairingResultStatus.TooManyConnections => "The device is connected to too many others. Disconnect one, then try again.",
        DevicePairingResultStatus.AuthenticationTimeout => "The device took too long to answer. Make sure it is still in pairing mode.",
        DevicePairingResultStatus.RejectedByHandler => "Not paired, because the numbers weren't the same.",
        DevicePairingResultStatus.OperationAlreadyInProgress => "Windows is already pairing this device.",
        DevicePairingResultStatus.AccessDenied => "Windows doesn't allow pairing from an app here. Pair it in Bluetooth settings.",
        _ => "Couldn't pair. Make sure the device is still in pairing mode, or pair it in Bluetooth settings.",
    };
}
