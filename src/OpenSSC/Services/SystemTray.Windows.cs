namespace OpenSSC.Services;

/// <summary>Whether there is a place for OpenSSC's icon. Windows always has its notification area.</summary>
public static class SystemTray
{
    public static bool IsAvailable => true;

    public static Task WatchAsync() => Task.CompletedTask;
}
