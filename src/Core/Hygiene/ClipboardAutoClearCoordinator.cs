namespace passX.Core.Hygiene;

public sealed class ClipboardAutoClearCoordinator : IDisposable
{
    public static readonly TimeSpan DefaultAutoClearDelay = TimeSpan.FromSeconds(30);

    private readonly IClipboardService _clipboardService;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _autoClearDelay;
    private readonly object _gate = new();
    private CancellationTokenSource? _activeCts;
    private bool _disposed;

    public ClipboardAutoClearCoordinator(
        IClipboardService clipboardService,
        TimeSpan? autoClearDelay = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(clipboardService);
        _clipboardService = clipboardService;
        _autoClearDelay = autoClearDelay ?? DefaultAutoClearDelay;
        if (_autoClearDelay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(autoClearDelay), "Auto-clear delay must be positive.");
        }

        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public int RemainingSeconds { get; private set; }
    public bool IsCountdownActive => RemainingSeconds > 0;

    public event Action<int>? CountdownChanged;
    public event Action? ClipboardCleared;

    public async Task CopyWithAutoClearAsync(string secret, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrEmpty(secret))
        {
            return;
        }

        CancellationTokenSource cts = ReplaceActiveCts();
        await _clipboardService.SetTextAsync(secret).ConfigureAwait(false);

        int totalSeconds = Math.Max(1, (int)Math.Ceiling(_autoClearDelay.TotalSeconds));
        UpdateRemaining(totalSeconds);

        _ = RunCountdownAsync(totalSeconds, cts, cancellationToken);
    }

    public async Task ClearNowAsync()
    {
        CancelActiveCts();
        UpdateRemaining(0);
        await _clipboardService.ClearAsync().ConfigureAwait(false);
        ClipboardCleared?.Invoke();
    }

    private async Task RunCountdownAsync(
        int totalSeconds,
        CancellationTokenSource ownCts,
        CancellationToken externalToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ownCts.Token, externalToken);
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _timeProvider);
            int remaining = totalSeconds;

            while (remaining > 0 && await timer.WaitForNextTickAsync(linked.Token).ConfigureAwait(false))
            {
                remaining--;
                UpdateRemaining(remaining);
            }

            if (!linked.IsCancellationRequested)
            {
                await _clipboardService.ClearAsync().ConfigureAwait(false);
                ClipboardCleared?.Invoke();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private CancellationTokenSource ReplaceActiveCts()
    {
        var next = new CancellationTokenSource();
        CancellationTokenSource? previous;
        lock (_gate)
        {
            previous = _activeCts;
            _activeCts = next;
        }

        if (previous is not null)
        {
            previous.Cancel();
            previous.Dispose();
        }

        return next;
    }

    private void CancelActiveCts()
    {
        CancellationTokenSource? previous;
        lock (_gate)
        {
            previous = _activeCts;
            _activeCts = null;
        }

        if (previous is not null)
        {
            previous.Cancel();
            previous.Dispose();
        }
    }

    private void UpdateRemaining(int seconds)
    {
        RemainingSeconds = seconds;
        CountdownChanged?.Invoke(seconds);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancelActiveCts();
    }
}
