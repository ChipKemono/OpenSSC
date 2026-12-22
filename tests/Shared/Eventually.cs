namespace OpenSSC.Testing;

/// <summary>Waits for work on other threads. Returns as soon as the condition holds, so it isn't a fixed sleep.</summary>
public static class Eventually
{
    public static async Task TrueAsync(Func<bool> condition, string? what = null, double seconds = 10)
    {
        long start = TimeProvider.System.GetTimestamp();
        while (!condition())
        {
            if (TimeProvider.System.GetElapsedTime(start).TotalSeconds > seconds)
                throw new TimeoutException($"Didn't happen within {seconds} s: {what ?? "the condition"}");
            await Task.Delay(2);
        }
    }
}
