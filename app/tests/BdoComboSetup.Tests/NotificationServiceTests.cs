using BdoComboSetup.Core.Logging;
using BdoComboSetup.Core.Notifications;
using Xunit;

namespace BdoComboSetup.Tests;

/// <summary>
/// The notification service without UI: adding, de-duplication, the auto-close times (with a fake clock), the limit of visible
/// cards, closing and the action. The logger writes to a temporary folder that is removed with the test.
/// </summary>
public sealed class NotificationServiceTests : IDisposable
{
    private readonly string _logDirectory = Path.Combine(Path.GetTempPath(), "BDOTempo-tests-" + Guid.NewGuid().ToString("N"));
    private readonly AppLogger _logger;
    private readonly FakeClock _clock = new();
    private readonly NotificationService _service;

    public NotificationServiceTests()
    {
        _logger = new AppLogger(_logDirectory, "notification-tests");
        _service = new NotificationService(_clock, _logger);
    }

    public void Dispose()
    {
        _service.Dispose();
        _logger.Dispose();
        Directory.Delete(_logDirectory, recursive: true);
    }

    [Fact]
    public void Show_AddsTheNotification_WithItsKindTitleAndMessage()
    {
        var id = _service.Show(NotificationKind.Warning, "Folder missing", "Pick another folder");

        var item = Assert.Single(_service.Items);
        Assert.Equal(id, item.Id);
        Assert.Equal(NotificationKind.Warning, item.Kind);
        Assert.Equal("Folder missing", item.Title);
        Assert.Equal("Pick another folder", item.Message);
        Assert.Null(item.AutoCloseAfter);
    }

    [Fact]
    public void Show_AnIdenticalVisibleNotification_IsNotAddedTwice()
    {
        var first = _service.Show(NotificationKind.Error, "Save failed");

        var second = _service.Show(NotificationKind.Error, "Save failed");

        Assert.Equal(first, second);
        Assert.Single(_service.Items);
    }

    [Fact]
    public void Show_TheSameTextOfAnotherKind_IsAddedAsAnotherNotification()
    {
        _service.Show(NotificationKind.Success, "Saved");

        _service.Show(NotificationKind.Error, "Saved");

        Assert.Equal(2, _service.Items.Count);
    }

    [Fact]
    public void Success_ClosesByItself_After5Seconds()
    {
        _service.Show(NotificationKind.Success, "Saved");

        _clock.Advance(TimeSpan.FromSeconds(4.9));
        Assert.Single(_service.Items);

        _clock.Advance(TimeSpan.FromSeconds(0.2));
        Assert.Empty(_service.Items);
    }

    [Fact]
    public void Information_ClosesByItself_After8Seconds()
    {
        _service.Show(NotificationKind.Information, "Update available");

        _clock.Advance(TimeSpan.FromSeconds(7.9));
        Assert.Single(_service.Items);

        _clock.Advance(TimeSpan.FromSeconds(0.2));
        Assert.Empty(_service.Items);
    }

    [Fact]
    public void Warning_And_Error_StayUntilClosed()
    {
        _service.Show(NotificationKind.Warning, "Restart to apply the changes");
        _service.Show(NotificationKind.Error, "Update failed");

        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(2, _service.Items.Count);
    }

    [Fact]
    public void IdenticalNotification_RestartsItsAutoCloseTime()
    {
        _service.Show(NotificationKind.Success, "Saved");
        _clock.Advance(TimeSpan.FromSeconds(4));

        _service.Show(NotificationKind.Success, "Saved");
        _clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Single(_service.Items);

        _clock.Advance(TimeSpan.FromSeconds(1.1));
        Assert.Empty(_service.Items);
    }

    [Fact]
    public void FifthNotification_RemovesTheOldest()
    {
        var first = _service.Show(NotificationKind.Warning, "Warning 1");
        var second = _service.Show(NotificationKind.Warning, "Warning 2");
        var third = _service.Show(NotificationKind.Warning, "Warning 3");
        var fourth = _service.Show(NotificationKind.Warning, "Warning 4");

        var fifth = _service.Show(NotificationKind.Warning, "Warning 5");

        Assert.Equal(NotificationService.MaxVisible, _service.Items.Count);
        Assert.Equal(new[] { second, third, fourth, fifth }, _service.Items.Select(item => item.Id));
        Assert.DoesNotContain(first, _service.Items.Select(item => item.Id));
    }

    [Fact]
    public void Close_RemovesTheNotification_AndACloseAgainIsNoOp()
    {
        var id = _service.Show(NotificationKind.Error, "Failed");

        Assert.True(_service.Close(id, NotificationCloseReason.UserDismissed));

        Assert.Empty(_service.Items);
        Assert.False(_service.Close(id));
    }

    [Fact]
    public void Activate_RunsTheAction_AndCloses()
    {
        var ran = 0;
        var id = _service.Show(NotificationKind.Warning, "Restart to apply the changes", "The language changed", "Restart now", () => ran++);

        Assert.True(_service.Activate(id));

        Assert.Equal(1, ran);
        Assert.Empty(_service.Items);
    }

    /// <summary>A clock the tests move by hand: a timer fires when <see cref="Advance"/> passes its due time.</summary>
    private sealed class FakeClock : TimeProvider
    {
        private readonly List<FakeTimer> _timers = [];
        private DateTimeOffset _now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new FakeTimer(this, callback, state, _now + dueTime);
            _timers.Add(timer);
            return timer;
        }

        /// <summary>Moves the clock forward, firing every timer that comes due on the way, in due-time order.</summary>
        public void Advance(TimeSpan by)
        {
            var target = _now + by;
            while (true)
            {
                var next = _timers.Where(timer => timer.Due <= target).OrderBy(timer => timer.Due).FirstOrDefault();
                if (next is null)
                {
                    break;
                }

                _now = next.Due;
                _timers.Remove(next);
                next.Fire();
            }

            _now = target;
        }

        private void Forget(FakeTimer timer) => _timers.Remove(timer);

        private sealed class FakeTimer : ITimer
        {
            private readonly FakeClock _clock;
            private readonly TimerCallback _callback;
            private readonly object? _state;

            public FakeTimer(FakeClock clock, TimerCallback callback, object? state, DateTimeOffset due)
            {
                _clock = clock;
                _callback = callback;
                _state = state;
                Due = due;
            }

            public DateTimeOffset Due { get; private set; }

            public void Fire() => _callback(_state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = _clock.GetUtcNow() + dueTime;
                return true;
            }

            public void Dispose() => _clock.Forget(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
