using Microsoft.EntityFrameworkCore;
using Statnice.Application.Usage;
using Statnice.Domain.Usage;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Usage;

internal sealed class UsageLedger(StatniceDbContext db) : IUsageLedger
{
    // A plain INSERT rather than SaveChanges, which would also save whatever else the request has changed so far,
    // e.g. a document being indexed.
    public async Task RecordAsync(UsageEntry entry, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "UsageEntries" ("Kind", "Cost", "RecordedAt")
            VALUES ({entry.Kind.ToString()}, {entry.Cost}, {entry.RecordedAt.ToUniversalTime()})
            """,
            cancellationToken);

    public async Task<UsageTotal> TotalAsync(DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken)
    {
        // timestamptz parameters must be in UTC.
        var (startUtc, endUtc) = (since.ToUniversalTime(), until.ToUniversalTime());
        var total = await db.UsageEntries
            .Where(e => e.RecordedAt >= startUtc && e.RecordedAt < endUtc)
            .GroupBy(_ => 1)
            .Select(g => new UsageTotal(g.Count(), g.Sum(e => e.Cost)))
            .SingleOrDefaultAsync(cancellationToken);
        return total ?? new UsageTotal(0, 0m);
    }
}
