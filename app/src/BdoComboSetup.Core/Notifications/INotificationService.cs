using System.Collections.ObjectModel;

namespace BdoComboSetup.Core.Notifications;

/// <summary>
/// The app's notifications, shown as cards in the bottom-right corner. Show, Close and Activate run on the UI thread; the
/// view models publish through this interface and never touch the UI.
/// </summary>
public interface INotificationService
{
    /// <summary>The visible notifications, oldest first. The host binds to it.</summary>
    ReadOnlyObservableCollection<NotificationItem> Items { get; }

    /// <summary>
    /// Shows a notification and returns its id. An identical notification (same kind, title and message) that is already
    /// visible is not added twice: its id is returned and its auto-close time starts again.
    /// </summary>
    Guid Show(NotificationKind kind, string title, string? message = null, string? actionLabel = null, Action? action = null);

    /// <summary>Closes a visible notification. False when it is not visible (already closed or timed out).</summary>
    bool Close(Guid id, NotificationCloseReason reason = NotificationCloseReason.ClosedByApp);

    /// <summary>Runs the notification's action, then closes it. False when it is not visible.</summary>
    bool Activate(Guid id);
}
