// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Testing;

// Time passes only when a test says so.
internal sealed class ManualClock : TimeProvider
{
    private static readonly TimeSpan WatchLimit = TimeSpan.FromSeconds(60);

    private readonly Lock _sync = new();
    private readonly HashSet<ManualTimer> _timers = [];
    private readonly List<TimerWatch> _watches = [];
    private TimeSpan _now = TimeSpan.FromSeconds(1);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        lock (_sync)
        {
            return _now.Ticks;
        }
    }

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(GetTimestamp());

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, () => callback(state));
        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(TimeSpan elapsed)
    {
        ManualTimer[] due;
        lock (_sync)
        {
            _now += elapsed;
            due = [.. _timers.Where(timer => timer.DueAt <= _now)];
            _timers.ExceptWith(due);
        }

        Array.ForEach(due, timer => timer.Fire());
    }

    public void AdvanceToNextTimer()
    {
        TimeSpan untilDue;
        lock (_sync)
        {
            untilDue = _timers.Min(timer => timer.DueAt) - _now;
        }

        Advance(untilDue);
    }

    public Task TimersSetAsync(int count) => WatchAsync(() => _timers.Count >= count);

    public Task TimerSetAsync(TimeSpan dueTime) => WatchAsync(() => _timers.Any(timer => timer.DueAt == _now + dueTime));

    private Task WatchAsync(Func<bool> isSet)
    {
        lock (_sync)
        {
            var watch = new TimerWatch(isSet, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            _watches.Add(watch);
            CompleteWatches();
            return watch.Completion.Task.WaitAsync(WatchLimit);
        }
    }

    private void CompleteWatches()
        => _watches.RemoveAll(watch => watch.IsSet() && watch.Completion.TrySetResult());

    private sealed record TimerWatch(Func<bool> IsSet, TaskCompletionSource Completion);

    private sealed class ManualTimer(ManualClock clock, Action fire) : ITimer
    {
        public TimeSpan DueAt { get; private set; }

        public void Fire() => fire();

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (period != Timeout.InfiniteTimeSpan)
            {
                throw new NotSupportedException("The manual clock has no repeating timers.");
            }

            lock (clock._sync)
            {
                clock._timers.Remove(this);
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    DueAt = clock._now + dueTime;
                    clock._timers.Add(this);
                    clock.CompleteWatches();
                }
            }

            return true;
        }

        public void Dispose()
        {
            lock (clock._sync)
            {
                clock._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
