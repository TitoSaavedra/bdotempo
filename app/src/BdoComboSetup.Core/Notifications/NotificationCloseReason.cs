namespace BdoComboSetup.Core.Notifications;

/// <summary>Why a notification left the screen. It is written to the log.</summary>
public enum NotificationCloseReason
{
    /// <summary>The user clicked the close button.</summary>
    UserDismissed,

    /// <summary>The user clicked the notification's action; the action ran first.</summary>
    ActionInvoked,

    /// <summary>The auto-close time of its kind passed.</summary>
    TimedOut,

    /// <summary>A newer notification needed the place: the oldest one left.</summary>
    LimitReached,

    /// <summary>The app closed it (the message is no longer true, or its owner replaced it).</summary>
    ClosedByApp,
}
