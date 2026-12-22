using Avalonia.Controls;

namespace OpenSSC.Services;

/// <summary>
/// A window that is hidden and shown again rather than closed. It is created when it is first needed,
/// and again if something did close it (Task Manager, or a sign-out that was called off), because
/// Avalonia can't show a closed window.
/// </summary>
public sealed class ReusableWindow<T>(Func<T> create) where T : Window
{
    private T? _window;

    public T Get()
    {
        if (_window is not null) return _window;
        var window = _window = create();
        window.Closed += (_, _) => _window = null;
        return window;
    }
}
