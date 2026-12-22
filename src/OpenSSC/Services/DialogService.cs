using Avalonia.Controls;
using FluentAvalonia.UI.Controls;

namespace OpenSSC.Services;

/// <summary>
/// Shows questions as Fluent content dialogs over the main window. A device can ask a question
/// while OpenSSC sits in the notification area, so the window is brought up first.
/// </summary>
public sealed class DialogService(Func<Window> showMainWindow) : IDialogService
{
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Cancel")
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 440 },
            PrimaryButtonText = confirmText,
            CloseButtonText = cancelText,
            DefaultButton = FAContentDialogButton.Close,
        };
        return await ShowAsync(dialog) == FAContentDialogResult.Primary;
    }

    public async Task InformAsync(string title, string message)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 440 },
            CloseButtonText = "OK",
            DefaultButton = FAContentDialogButton.Close,
        };
        await ShowAsync(dialog);
    }

    public async Task<int?> ChooseAsync(string title, string message, string first, string second, string cancelText = "Cancel")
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
        return await ShowAsync(dialog) switch
        {
            FAContentDialogResult.Primary => 0,
            FAContentDialogResult.Secondary => 1,
            _ => null,
        };
    }

    private async Task<FAContentDialogResult> ShowAsync(FAContentDialog dialog)
    {
        await _oneAtATime.WaitAsync();
        try
        {
            var window = showMainWindow();
            return await dialog.ShowAsync(window);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }
}
