using System.Net.Sockets;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>
/// Makes sure OpenSSC runs once. A second launch asks the first one to show its window. .NET has no
/// named events on Linux, and its named mutexes count per terminal session, so this uses a locked file
/// and a socket next to it. The system lets go of the lock when the process ends, however it ends.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly FileStream _lock;
    private readonly string _socketPath;
    private Socket? _listener;

    private SingleInstance(FileStream held, string socketPath) => (_lock, _socketPath) = (held, socketPath);

    /// <summary>Null when OpenSSC is running already (probably in the notification area). It has been asked to show its window then.</summary>
    public static SingleInstance? Claim(StartupOptions options) => Claim(options, DefaultFolder());

    internal static SingleInstance? Claim(StartupOptions options, string folder)
    {
        string path = Path.Combine(folder, options.Demo ? "openssc-demo" : "openssc");
        Directory.CreateDirectory(folder);
        try
        {
            return new SingleInstance(new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), path + ".sock");
        }
        catch (IOException)
        {
            AskToShow(path + ".sock");
            return null;
        }
    }

    /// <summary>The folder for things that last as long as the user is signed in, which only they can open.</summary>
    private static string DefaultFolder() => Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime && Directory.Exists(runtime)
        ? runtime
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "OpenSSC");

    private static void AskToShow(string socketPath)
    {
        // The first one may still be starting.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                socket.Connect(new UnixDomainSocketEndPoint(socketPath));
                return;
            }
            catch (SocketException)
            {
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>Calls <paramref name="show"/> on another thread each time OpenSSC is launched again.</summary>
    public void Listen(Action show)
    {
        try
        {
            File.Delete(_socketPath); // left behind when OpenSSC was killed; the lock says nobody uses it
            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(_socketPath));
            _listener.Listen();
            AcceptAsync(_listener, show).LogFailure("Listening for a second launch");
        }
        catch (Exception ex) when (ex is SocketException or IOException or UnauthorizedAccessException)
        {
            Log.Error("A second launch won't be able to show the window", ex);
        }
    }

    private static async Task AcceptAsync(Socket listener, Action show)
    {
        while (true)
        {
            try
            {
                (await listener.AcceptAsync().ConfigureAwait(false)).Dispose();
            }
            catch (Exception ex) when (ex is ObjectDisposedException or SocketException { SocketErrorCode: SocketError.OperationAborted })
            {
                return; // OpenSSC is ending
            }
            show();
        }
    }

    public void Dispose()
    {
        _listener?.Dispose(); // deletes the socket's file too
        _lock.Dispose();
    }
}
