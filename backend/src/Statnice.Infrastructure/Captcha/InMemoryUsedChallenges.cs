using System.Collections.Concurrent;
using Statnice.Application.Captcha;

namespace Statnice.Infrastructure.Captcha;

/// <summary>
/// The used challenges in this process's memory (L2): there is one backend instance, and a restart only lets a
/// solution be replayed within the rest of its lifetime, which is acceptable (ADR-0008). Expired entries are swept
/// out as new ones arrive, so memory stays bounded by the challenges used within one lifetime.
/// </summary>
internal sealed class InMemoryUsedChallenges(TimeProvider clock) : IUsedChallenges
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _used = new(StringComparer.Ordinal);
    private DateTimeOffset _nextSweep = DateTimeOffset.MinValue;

    public Task<bool> TryUseAsync(string challenge, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        SweepExpired();
        return Task.FromResult(_used.TryAdd(challenge, expiresAt));
    }

    private void SweepExpired()
    {
        var now = clock.GetUtcNow();
        if (now < _nextSweep)
        {
            return;
        }

        _nextSweep = now + SweepInterval;
        foreach (var (challenge, expiresAt) in _used)
        {
            if (expiresAt <= now)
            {
                _used.TryRemove(challenge, out _);
            }
        }
    }
}
