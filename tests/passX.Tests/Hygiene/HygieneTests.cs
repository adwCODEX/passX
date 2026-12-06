using passX.Core.Hygiene;
using Xunit;

namespace passX.Tests.Hygiene;

public class HygieneTests
{
    private sealed class FakeClipboardService : IClipboardService
    {
        public string? CurrentText { get; private set; }
        public int SetCount { get; private set; }
        public int ClearCount { get; private set; }

        public Task SetTextAsync(string text)
        {
            CurrentText = text;
            SetCount++;
            return Task.CompletedTask;
        }

        public Task ClearAsync()
        {
            CurrentText = null;
            ClearCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        private readonly List<ManualTimer> _timers = [];
        private readonly object _gate = new();

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
            {
                return _now;
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state, dueTime, period);
            lock (_gate)
            {
                _timers.Add(timer);
            }

            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            List<ManualTimer> toFire = [];
            lock (_gate)
            {
                _now += delta;
                foreach (ManualTimer timer in _timers)
                {
                    if (!timer.Disposed && timer.NextFire <= _now)
                    {
                        toFire.Add(timer);
                    }
                }
            }

            foreach (ManualTimer timer in toFire)
            {
                timer.Fire(_now);
            }
        }

        private void RemoveTimer(ManualTimer timer)
        {
            lock (_gate)
            {
                _timers.Remove(timer);
            }
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly ManualTimeProvider _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private TimeSpan _period;

            public ManualTimer(
                ManualTimeProvider owner,
                TimerCallback callback,
                object? state,
                TimeSpan dueTime,
                TimeSpan period)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
                _period = period;
                NextFire = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : owner.GetUtcNow() + dueTime;
            }

            public DateTimeOffset NextFire { get; private set; }
            public bool Disposed { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (Disposed) return false;
                _period = period;
                NextFire = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : _owner.GetUtcNow() + dueTime;
                return true;
            }

            public void Fire(DateTimeOffset now)
            {
                if (Disposed) return;
                NextFire = _period == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : now + _period;
                _callback(_state);
            }

            public void Dispose()
            {
                Disposed = true;
                _owner.RemoveTimer(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    [Fact]
    public async Task ClipboardAutoClear_ClearsClipboardAfterConfiguredSeconds()
    {
        var clipboard = new FakeClipboardService();
        var time = new ManualTimeProvider();
        using var coordinator = new ClipboardAutoClearCoordinator(clipboard, TimeSpan.FromSeconds(3), time);

        var clearedTcs = new TaskCompletionSource();
        coordinator.ClipboardCleared += () => clearedTcs.TrySetResult();

        await coordinator.CopyWithAutoClearAsync("my-secret");
        Assert.Equal("my-secret", clipboard.CurrentText);
        Assert.Equal(3, coordinator.RemainingSeconds);

        for (int i = 0; i < 3; i++)
        {
            await Task.Yield();
            time.Advance(TimeSpan.FromSeconds(1));
        }

        await clearedTcs.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Null(clipboard.CurrentText);
        Assert.Equal(1, clipboard.ClearCount);
        Assert.Equal(0, coordinator.RemainingSeconds);
    }

    [Fact]
    public async Task ClipboardAutoClear_ClearNow_CancelsCountdownAndClearsImmediately()
    {
        var clipboard = new FakeClipboardService();
        var time = new ManualTimeProvider();
        using var coordinator = new ClipboardAutoClearCoordinator(clipboard, TimeSpan.FromSeconds(30), time);

        await coordinator.CopyWithAutoClearAsync("secret-1");
        Assert.True(coordinator.IsCountdownActive);

        await coordinator.ClearNowAsync();
        Assert.Null(clipboard.CurrentText);
        Assert.False(coordinator.IsCountdownActive);
        Assert.Equal(1, clipboard.ClearCount);
    }

    [Fact]
    public async Task InactivityMonitor_ResetActivityPostponesTimeout_ThenFiresWhenIdle()
    {
        var time = new ManualTimeProvider();
        using var monitor = new InactivityMonitor(TimeSpan.FromSeconds(5), time);

        var timedOutTcs = new TaskCompletionSource();
        monitor.TimedOut += () => timedOutTcs.TrySetResult();

        monitor.Start();
        await Task.Yield();

        for (int i = 0; i < 3; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
        }
        Assert.False(timedOutTcs.Task.IsCompleted);

        monitor.ResetActivity();

        for (int i = 0; i < 4; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
        }
        Assert.False(timedOutTcs.Task.IsCompleted);

        time.Advance(TimeSpan.FromSeconds(1));
        await timedOutTcs.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(monitor.IsRunning);
    }
}
