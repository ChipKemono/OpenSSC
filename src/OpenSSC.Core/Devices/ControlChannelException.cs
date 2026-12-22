namespace OpenSSC.Core.Devices;

/// <summary>
/// The control channel could not be opened. The message is shown to the user, so it is written for
/// them; the cause belongs in the inner exception, which goes to the log.
/// </summary>
public class ControlChannelException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// The device answered, and has no Sony control service. Asking again soon won't change that, unlike
/// a device that couldn't be asked.
/// </summary>
public sealed class ControlServiceNotFoundException(string message) : ControlChannelException(message);
