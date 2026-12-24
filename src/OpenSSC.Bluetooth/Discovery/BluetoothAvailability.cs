namespace OpenSSC.Bluetooth.Discovery;

public enum BluetoothAvailability
{
    /// <summary>Not read yet, or the system didn't say.</summary>
    Unknown,
    NoAdapter,
    Off,
    On,
}
