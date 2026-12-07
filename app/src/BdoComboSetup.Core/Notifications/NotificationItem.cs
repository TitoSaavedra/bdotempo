namespace BdoComboSetup.Core.Notifications;

/// <summary>
/// One visible notification. The texts are already localized. <see cref="ActionLabel"/> and <see cref="OnAction"/> are the
/// optional primary button; <see cref="AutoCloseAfter"/> is null when the notification stays until it is closed.
/// </summary>
public sealed record NotificationItem(
    Guid Id,
    NotificationKind Kind,
    string Title,
    string? Message,
    string? ActionLabel,
    Action? OnAction,
    TimeSpan? AutoCloseAfter);
