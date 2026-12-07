namespace BdoComboSetup.Core.Notifications;

/// <summary>
/// The kind of a notification: its icon and tint in the UI, and when it closes by itself. Information closes after 8 seconds,
/// Success after 5; Warning and Error stay until they are closed.
/// </summary>
public enum NotificationKind
{
    Information,
    Success,
    Warning,
    Error,
}
