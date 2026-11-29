using System.Threading.RateLimiting;

namespace Statnice.Api.RateLimiting;

/// <summary>
/// A fixed-window limiter like <see cref="FixedWindowRateLimiter"/>, but reading the time from a
/// <see cref="TimeProvider"/> (the built-in one uses a stopwatch and timers), so tests can move the clock.
/// A window opens with the first request after the previous one ended; requests over the limit are
/// rejected at once, with the time left in the window as <see cref="MetadataName.RetryAfter"/>.
/// It keeps only a count, never anything about the requests themselves.
/// </summary>
internal sealed class ClockedFixedWindowRateLimiter : RateLimiter
{
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private readonly TimeProvider _clock;
    private readonly Lock _lock = new();
    private DateTimeOffset _windowEnd;
    private int _used;
    private long _successfulLeases;
    private long _failedLeases;

    public ClockedFixedWindowRateLimiter(int permitLimit, TimeSpan window, TimeProvider clock)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(permitLimit, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        _permitLimit = permitLimit;
        _window = window;
        _clock = clock;
        _windowEnd = clock.GetUtcNow();
    }

    /// <summary>How long the last window has been over; the partitioned limiter drops idle ones (a fresh one is the same).</summary>
    public override TimeSpan? IdleDuration
    {
        get
        {
            lock (_lock)
            {
                var now = _clock.GetUtcNow();
                return now >= _windowEnd ? now - _windowEnd : null;
            }
        }
    }

    public override RateLimiterStatistics? GetStatistics()
    {
        lock (_lock)
        {
            return new RateLimiterStatistics
            {
                CurrentAvailablePermits = _clock.GetUtcNow() >= _windowEnd ? _permitLimit : _permitLimit - _used,
                CurrentQueuedCount = 0,
                TotalSuccessfulLeases = _successfulLeases,
                TotalFailedLeases = _failedLeases,
            };
        }
    }

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(permitCount, _permitLimit);
        lock (_lock)
        {
            var now = _clock.GetUtcNow();
            if (now >= _windowEnd)
            {
                _windowEnd = now + _window;
                _used = 0;
            }

            if (_used + permitCount <= _permitLimit)
            {
                _used += permitCount;
                _successfulLeases++;
                return Lease.Acquired;
            }

            _failedLeases++;
            return new Lease(acquired: false, retryAfter: _windowEnd - now);
        }
    }

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
        ValueTask.FromResult(AttemptAcquireCore(permitCount));

    private sealed class Lease(bool acquired, TimeSpan? retryAfter) : RateLimitLease
    {
        public static readonly Lease Acquired = new(acquired: true, retryAfter: null);

        public override bool IsAcquired => acquired;

        public override IEnumerable<string> MetadataNames =>
            retryAfter is null ? [] : [MetadataName.RetryAfter.Name];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (retryAfter is { } value && metadataName == MetadataName.RetryAfter.Name)
            {
                metadata = value;
                return true;
            }

            metadata = null;
            return false;
        }
    }
}
