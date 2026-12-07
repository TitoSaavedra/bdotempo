using System.Collections.ObjectModel;
using System.Threading;
using BdoComboSetup.Core.Logging;

namespace BdoComboSetup.Core.Notifications;

/// <summary>
/// The notification service: a list of at most <see cref="MaxVisible"/> cards, oldest first. A new notification past the limit
/// removes the oldest. Success closes after 5 seconds and Information after 8; Warning and Error stay until closed. The clock
/// and the thread are injected: the timers come from <see cref="TimeProvider"/>, and expiries are handed to
/// <c>runOnUiThread</c> (the app passes the dispatcher; the tests run them at once). Every show and close is logged.
/// </summary>
public sealed class NotificationService : INotificationService, IDisposable
{
    /// <summary>How many notifications are visible at once.</summary>
    public const int MaxVisible = 4;

    /// <summary>How long a Success notification stays.</summary>
    public static readonly TimeSpan SuccessDuration = TimeSpan.FromSeconds(5);

    /// <summary>How long an Information notification stays.</summary>
    public static readonly TimeSpan InformationDuration = TimeSpan.FromSeconds(8);

    private readonly ObservableCollection<NotificationItem> _items = [];
    private readonly ReadOnlyObservableCollection<NotificationItem> _readOnlyItems;
    private readonly TimeProvider _clock;
    private readonly AppLogger _logger;
    private readonly Action<Action> _runOnUiThread;
    private readonly Dictionary<Guid, Schedule> _schedules = new();

    /// <param name="clock">The time source of the auto-close timers (<see cref="TimeProvider.System"/> in the app, a fake in the tests).</param>
    /// <param name="logger">The app logger; notifications are logged without their texts.</param>
    /// <param name="runOnUiThread">Runs an action on the UI thread. Null runs it at once.</param>
    public NotificationService(TimeProvider clock, AppLogger logger, Action<Action>? runOnUiThread = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);

        _clock = clock;
        _logger = logger;
        _runOnUiThread = runOnUiThread ?? (action => action());
        _readOnlyItems = new ReadOnlyObservableCollection<NotificationItem>(_items);
    }

    public ReadOnlyObservableCollection<NotificationItem> Items => _readOnlyItems;

    public Guid Show(NotificationKind kind, string title, string? message = null, string? actionLabel = null, Action? action = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var existing = _items.FirstOrDefault(item => item.Kind == kind && item.Title == title && item.Message == message);
        if (existing is not null)
        {
            if (existing.AutoCloseAfter is { } delay)
            {
                Schedule(existing.Id, delay);
            }

            _logger.Debug("notification.duplicate", "An identical notification is already visible; it is not added twice", new Dictionary<string, object?>
            {
                ["id"] = existing.Id.ToString("N"),
                ["kind"] = kind.ToString(),
            });
            return existing.Id;
        }

        while (_items.Count >= MaxVisible)
        {
            RemoveItem(_items[0], NotificationCloseReason.LimitReached);
        }

        var autoClose = AutoCloseFor(kind);
        var item = new NotificationItem(Guid.NewGuid(), kind, title, message, actionLabel, action, autoClose);
        _items.Add(item);
        if (autoClose is { } duration)
        {
            Schedule(item.Id, duration);
        }

        _logger.Info("notification.shown", "Notification shown", new Dictionary<string, object?>
        {
            ["id"] = item.Id.ToString("N"),
            ["kind"] = kind.ToString(),
            ["auto_close_seconds"] = autoClose?.TotalSeconds,
            ["visible"] = _items.Count,
        });
        return item.Id;
    }

    public bool Close(Guid id, NotificationCloseReason reason = NotificationCloseReason.ClosedByApp)
    {
        var item = _items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is null)
        {
            return false;
        }

        RemoveItem(item, reason);
        return true;
    }

    public bool Activate(Guid id)
    {
        var item = _items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is null)
        {
            return false;
        }

        if (item.OnAction is { } action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _logger.Error("notification.action_failed", "The notification's action failed", ex, new Dictionary<string, object?>
                {
                    ["id"] = id.ToString("N"),
                    ["kind"] = item.Kind.ToString(),
                });
            }
        }

        RemoveItem(item, NotificationCloseReason.ActionInvoked);
        return true;
    }

    public void Dispose()
    {
        foreach (var schedule in _schedules.Values)
        {
            schedule.Timer.Dispose();
        }

        _schedules.Clear();
    }

    /// <summary>The auto-close time of a kind; null when the notification stays until it is closed.</summary>
    private static TimeSpan? AutoCloseFor(NotificationKind kind) => kind switch
    {
        NotificationKind.Success => SuccessDuration,
        NotificationKind.Information => InformationDuration,
        _ => null,
    };

    /// <summary>Starts (or restarts) the auto-close timer of a notification. Each start has its own token, so an expiry that was already handed to the UI thread is ignored when the timer was restarted.</summary>
    private void Schedule(Guid id, TimeSpan delay)
    {
        CancelSchedule(id);
        var token = new object();
        var timer = _clock.CreateTimer(state => _runOnUiThread(() => ExpireScheduled(id, state)), token, delay, Timeout.InfiniteTimeSpan);
        _schedules[id] = new Schedule(timer, token);
    }

    private void ExpireScheduled(Guid id, object? token)
    {
        if (!_schedules.TryGetValue(id, out var schedule) || !ReferenceEquals(schedule.Token, token))
        {
            return;
        }

        var item = _items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is not null)
        {
            RemoveItem(item, NotificationCloseReason.TimedOut);
        }
    }

    private void CancelSchedule(Guid id)
    {
        if (_schedules.Remove(id, out var schedule))
        {
            schedule.Timer.Dispose();
        }
    }

    private void RemoveItem(NotificationItem item, NotificationCloseReason reason)
    {
        CancelSchedule(item.Id);
        if (!_items.Remove(item))
        {
            return;
        }

        _logger.Info("notification.closed", "Notification closed", new Dictionary<string, object?>
        {
            ["id"] = item.Id.ToString("N"),
            ["kind"] = item.Kind.ToString(),
            ["reason"] = reason.ToString(),
            ["visible"] = _items.Count,
        });
    }

    private sealed record Schedule(ITimer Timer, object Token);
}
