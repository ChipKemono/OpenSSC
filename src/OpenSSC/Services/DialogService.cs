using Avalonia.Controls;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;

namespace OpenSSC.Services;

/// <summary>
/// Shows questions as Fluent content dialogs over the main window. A device can ask a question
/// while OpenSSC sits in the notification area, so the window is brought up first.
/// </summary>
public sealed class DialogService(Func<Window> showMainWindow) : IDialogService
{
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Cancel", CancellationToken cancellationToken = default)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 440 },
            PrimaryButtonText = confirmText,
            CloseButtonText = cancelText,
            DefaultButton = FAContentDialogButton.Close,
        };
        return await ShowAsync(dialog, cancellationToken) == FAContentDialogResult.Primary;
    }

    public async Task InformAsync(string title, string message, CancellationToken cancellationToken = default)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 440 },
            CloseButtonText = "OK",
            DefaultButton = FAContentDialogButton.Close,
        };
        await ShowAsync(dialog, cancellationToken);
    }

    public async Task<int?> ChooseAsync(string title, string message, string first, string second, string cancelText = "Cancel", CancellationToken cancellationToken = default)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 440 },
            PrimaryButtonText = first,
            SecondaryButtonText = second,
            CloseButtonText = cancelText,
            DefaultButton = FAContentDialogButton.Primary,
        };
        return await ShowAsync(dialog, cancellationToken) switch
        {
            FAContentDialogResult.Primary => 0,
            FAContentDialogResult.Secondary => 1,
            _ => null,
        };
    }

    private async Task<FAContentDialogResult> ShowAsync(FAContentDialog dialog, CancellationToken cancellationToken)
    {
        // First, because an earlier question may still be open in the hidden window: until that one
        // is answered, this one can't be shown.
        var window = showMainWindow();
        try { await _oneAtATime.WaitAsync(cancellationToken); }
        catch (OperationCanceledException) { return FAContentDialogResult.None; }
        try
        {
            using var closing = cancellationToken.Register(() => Dispatcher.UIThread.Post(dialog.Hide));
            return await dialog.ShowAsync(window);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }
}
