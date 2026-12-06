namespace passX.Core.Hygiene;

public sealed class InactivityMonitor : IDisposable
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _timeProvider;
    private readonly object _gate = new();
    private TimeSpan _timeout;
    private DateTimeOffset _lastActivityUtc;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    public InactivityMonitor(TimeSpan? timeout = null, TimeProvider? timeProvider = null)
    {
        _timeout = timeout ?? DefaultTimeout;
        if (_timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Inactivity timeout must be positive.");
        }

        _timeProvider = timeProvider ?? TimeProvider.System;
        _lastActivityUtc = _timeProvider.GetUtcNow();
    }

    public TimeSpan Timeout
    {
        get
        {
            lock (_gate)
            {
                return _timeout;
            }
        }
        set
        {
            if (value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Inactivity timeout must be positive.");
            }

            lock (_gate)
            {
                _timeout = value;
                _lastActivityUtc = _timeProvider.GetUtcNow();
            }

            RemainingChanged?.Invoke(value);
        }
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _cts is not null;
            }
        }
    }

    public event Action<TimeSpan>? RemainingChanged;
    public event Action? TimedOut;

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        CancellationTokenSource next;
        lock (_gate)
        {
            StopLocked();
            _lastActivityUtc = _timeProvider.GetUtcNow();
            next = new CancellationTokenSource();
            _cts = next;
        }

        RemainingChanged?.Invoke(Timeout);
        _ = RunLoopAsync(next);
    }

    public void Stop()
    {
        lock (_gate)
        {
            StopLocked();
        }
    }

    public void ResetActivity()
    {
        TimeSpan currentTimeout;
        lock (_gate)
        {
            if (_cts is null || _disposed)
            {
                return;
            }

            _lastActivityUtc = _timeProvider.GetUtcNow();
            currentTimeout = _timeout;
        }

        RemainingChanged?.Invoke(currentTimeout);
    }

    private async Task RunLoopAsync(CancellationTokenSource cts)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _timeProvider);
            while (await timer.WaitForNextTickAsync(cts.Token).ConfigureAwait(false))
            {
                TimeSpan remaining;
                lock (_gate)
                {
                    if (_cts != cts)
                    {
                        return;
                    }

                    TimeSpan elapsed = _timeProvider.GetUtcNow() - _lastActivityUtc;
                    remaining = _timeout - elapsed;
                }

                if (remaining <= TimeSpan.Zero)
                {
                    Stop();
                    RemainingChanged?.Invoke(TimeSpan.Zero);
                    TimedOut?.Invoke();
                    return;
                }

                RemainingChanged?.Invoke(remaining);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void StopLocked()
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }
}
