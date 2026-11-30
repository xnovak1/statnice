using Statnice.Domain.Usage;

namespace Statnice.Application.Usage;

/// <summary>Port: the usage ledger, which keeps one entry per AI call (F9).</summary>
public interface IUsageLedger
{
    /// <summary>Adds the entry; it does not save any other pending change.</summary>
    Task RecordAsync(UsageEntry entry, CancellationToken cancellationToken);

    /// <summary>The calls recorded at or after <paramref name="since"/> and before <paramref name="until"/>.</summary>
    Task<UsageTotal> TotalAsync(DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken);
}

/// <summary>How many AI calls there were and what they cost together.</summary>
public sealed record UsageTotal(int Calls, decimal Cost);
