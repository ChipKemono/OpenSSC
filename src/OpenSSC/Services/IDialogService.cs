namespace OpenSSC.Services;

/// <summary>Modal questions to the user. View-models ask; the view layer decides how it looks.</summary>
public interface IDialogService
{
    /// <summary>Asks a yes/no question. Returns true when the user confirms.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Cancel");

    /// <summary>Tells the user something; completes when they close the message.</summary>
    Task InformAsync(string title, string message);

    /// <summary>Offers two choices plus cancel. Returns 0 or 1 for the choices, null for cancel.</summary>
    Task<int?> ChooseAsync(string title, string message, string first, string second, string cancelText = "Cancel");
}
