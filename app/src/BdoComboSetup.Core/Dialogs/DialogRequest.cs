using BdoComboSetup.Core.Notifications;

namespace BdoComboSetup.Core.Dialogs;

/// <summary>
/// What a dialog shows. All texts are already localized. A button whose text is null is not shown; the dialog needs at least
/// one button (Escape then gives Cancel). <see cref="Content"/> is the UI of the body (a list of rows, a text): the UI layer
/// shows it, the Core only carries it.
/// </summary>
/// <param name="Severity">The kind of the message: its icon and tint (the same kinds as the notifications).</param>
/// <param name="Title">The bold line at the top of the card.</param>
/// <param name="Message">An optional line under the title.</param>
/// <param name="Content">An optional body (UI content), shown between the message and the buttons; it scrolls when it is long.</param>
/// <param name="PrimaryText">The text of the primary button (the accent one, at the right). Null: no primary button.</param>
/// <param name="SecondaryText">The text of the secondary button. Null: no secondary button.</param>
/// <param name="CancelText">The text of the cancel button. Null: no cancel button.</param>
/// <param name="DefaultButton">The button that is focused when the dialog opens and that Enter activates.</param>
/// <param name="IsPrimaryDestructive">True when the primary action deletes or overwrites something: its button is drawn in the critical color.</param>
public sealed record DialogRequest(
    NotificationKind Severity,
    string Title,
    string? Message = null,
    object? Content = null,
    string? PrimaryText = null,
    string? SecondaryText = null,
    string? CancelText = null,
    DialogResult DefaultButton = DialogResult.Primary,
    bool IsPrimaryDestructive = false);
