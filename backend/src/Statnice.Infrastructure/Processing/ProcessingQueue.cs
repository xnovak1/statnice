using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Processing;

/// <summary>
/// The processing queue in PostgreSQL (ADR-0009): a job is claimed with <c>FOR UPDATE SKIP LOCKED</c>, so concurrent
/// workers never take the same one, and then held by a lease rather than an open transaction.
/// </summary>
internal sealed class ProcessingQueue(StatniceDbContext db, ProcessingSignal signal, IServiceScopeFactory scopeFactory)
    : IProcessingQueue
{
    public async Task EnqueueAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        db.ProcessingJobs.Add(job);
        // Also saves the document added or changed for the job in this scope: both or neither.
        await db.SaveChangesAsync(cancellationToken);
        signal.Notify();
    }

    public async Task<ProcessingJob?> ClaimNextAsync(DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        // timestamptz parameters must be in UTC.
        var (nowUtc, leaseUntilUtc) = (now.ToUniversalTime(), leaseUntil.ToUniversalTime());
        var claimed = await db.ProcessingJobs
            .FromSql(
                $"""
                UPDATE "ProcessingJobs"
                SET "Attempts" = "Attempts" + 1, "LeaseUntil" = {leaseUntilUtc}
                WHERE "Id" = (
                    SELECT "Id" FROM "ProcessingJobs"
                    WHERE "AvailableAt" <= {nowUtc} AND ("LeaseUntil" IS NULL OR "LeaseUntil" <= {nowUtc})
                    ORDER BY "AvailableAt", "Id"
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                RETURNING *
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return claimed.SingleOrDefault();
    }

    public async Task CompleteAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.ProcessingJobs.Where(j => j.Id == jobId).ExecuteDeleteAsync(cancellationToken);

    public async Task ReleaseAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.ProcessingJobs.Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.LeaseUntil, (DateTimeOffset?)null), cancellationToken);

    public async Task RenewLeaseAsync(Guid jobId, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        // The job runs on this scope's DbContext meanwhile, and a DbContext cannot do two things at once.
        await using var scope = scopeFactory.CreateAsyncScope();
        var leaseUntilUtc = leaseUntil.ToUniversalTime();
        await scope.ServiceProvider.GetRequiredService<StatniceDbContext>().ProcessingJobs.Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.LeaseUntil, leaseUntilUtc), cancellationToken);
    }

    public async Task RetryLaterAsync(Guid jobId, DateTimeOffset availableAt, DocumentFailure? failure, CancellationToken cancellationToken)
    {
        var availableAtUtc = availableAt.ToUniversalTime();
        await db.ProcessingJobs.Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(j => j.AvailableAt, availableAtUtc)
                    .SetProperty(j => j.LeaseUntil, (DateTimeOffset?)null)
                    .SetProperty(j => j.LastFailure, failure),
                cancellationToken);
    }
}
