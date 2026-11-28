using System.Net;

namespace Statnice.Application.Admin;

/// <summary>
/// Limits log-in attempts per client IP address: after <see cref="MaxAttempts"/> failed attempts
/// within <see cref="Window"/>, that address is blocked until the window ends. Blocking per address
/// rather than per account means an attacker can lock out only themselves, never the admin
/// (ADR-0007). A successful log-in clears the address's count.
/// </summary>
/// <remarks>
/// Counts live in memory: there is one API instance, and a restart only hands an attacker a
/// fresh set of attempts. Attempts are counted when they start, so parallel requests cannot get
/// more than <see cref="MaxAttempts"/> password checks.
/// </remarks>
public sealed class LogInThrottle(TimeProvider clock)
{
    public const int MaxAttempts = 5;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    /// <summary>Above this many tracked addresses, expired ones are dropped so memory stays bounded.</summary>
    private const int PruneThreshold = 10_000;

    private readonly Lock _gate = new();
    private readonly Dictionary<IPAddress, Attempts> _attempts = [];

    /// <summary>Records an attempt from <paramref name="client"/>; returns false when the address is blocked.</summary>
    public bool TryStartAttempt(IPAddress client)
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (!_attempts.TryGetValue(client, out var attempts) || attempts.WindowEnd <= now)
            {
                PruneExpired(now);
                attempts = new Attempts(0, now + Window);
            }

            if (attempts.Count >= MaxAttempts)
            {
                return false;
            }

            _attempts[client] = attempts with { Count = attempts.Count + 1 };
            return true;
        }
    }

    /// <summary>The address logged in successfully: forget its failed attempts.</summary>
    public void Succeeded(IPAddress client)
    {
        lock (_gate)
        {
            _attempts.Remove(client);
        }
    }

    private void PruneExpired(DateTimeOffset now)
    {
        if (_attempts.Count < PruneThreshold)
        {
            return;
        }

        foreach (var expired in _attempts.Where(a => a.Value.WindowEnd <= now).Select(a => a.Key).ToList())
        {
            _attempts.Remove(expired);
        }
    }

    private sealed record Attempts(int Count, DateTimeOffset WindowEnd);
}
