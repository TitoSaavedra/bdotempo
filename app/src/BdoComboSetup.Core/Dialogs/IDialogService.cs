namespace BdoComboSetup.Core.Dialogs;

/// <summary>
/// The app's centered dialogs: a card over a dimmed window that asks for a decision (choose a character, confirm a write,
/// release notes). Requests are answered one at a time; a request made while another one is open waits for its turn.
/// The view models call this interface and never touch the UI.
/// </summary>
public interface IDialogService
{
    /// <summary>Shows the dialog and completes with the button the user chose (Escape gives Cancel).</summary>
    Task<DialogResult> ShowAsync(DialogRequest request);
}
