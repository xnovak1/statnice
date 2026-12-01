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
internal sealed class ProcessingJobs(StatniceDbContext db, ProcessingSignal signal, IServiceScopeFactory scopeFactory)
    : IProcessingJobs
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

    public async Task<JobCompletion> CompleteAsync(
        ProcessingJob claim, Document? document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Locking the document's row makes a concurrent delete wait for this save, or this save see the delete; locking
        // the job's row makes a claim by another worker skip it until this one has finished.
        if (document is not null && !await LockAsync(
                $"""SELECT "Id" AS "Value" FROM "Documents" WHERE "Id" = {document.Id} FOR UPDATE""", cancellationToken))
        {
            db.ChangeTracker.Clear();
            return JobCompletion.DocumentDeleted;
        }

        if (!await LockAsync(
                $"""SELECT "Id" AS "Value" FROM "ProcessingJobs" WHERE "Id" = {claim.Id} AND "Attempts" = {claim.Attempts} FOR UPDATE""",
                cancellationToken))
        {
            db.ChangeTracker.Clear();
            return document is null ? JobCompletion.DocumentDeleted : JobCompletion.LeaseLost;
        }

        if (document is not null)
        {
            await db.Chunks.Where(c => c.DocumentId == document.Id).ExecuteDeleteAsync(cancellationToken);
            db.Chunks.AddRange(chunks);
            await db.SaveChangesAsync(cancellationToken);
        }

        await Claimed(claim).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return JobCompletion.Completed;
    }

    public async Task ReleaseAsync(ProcessingJob claim, CancellationToken cancellationToken) =>
        await Claimed(claim).ExecuteUpdateAsync(set => set.SetProperty(j => j.LeaseUntil, (DateTimeOffset?)null), cancellationToken);

    public async Task<bool> RenewLeaseAsync(ProcessingJob claim, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        // The job runs on this scope's DbContext meanwhile, and a DbContext cannot do two things at once.
        await using var scope = scopeFactory.CreateAsyncScope();
        var leaseUntilUtc = leaseUntil.ToUniversalTime();
        var jobs = scope.ServiceProvider.GetRequiredService<StatniceDbContext>().ProcessingJobs;
        return await Claimed(jobs, claim).ExecuteUpdateAsync(set => set.SetProperty(j => j.LeaseUntil, leaseUntilUtc), cancellationToken) > 0;
    }

    public async Task<bool> RetryLaterAsync(
        ProcessingJob claim, DateTimeOffset availableAt, DocumentFailure? failure, CancellationToken cancellationToken)
    {
        var availableAtUtc = availableAt.ToUniversalTime();
        return await Claimed(claim)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(j => j.AvailableAt, availableAtUtc)
                    .SetProperty(j => j.LeaseUntil, (DateTimeOffset?)null)
                    .SetProperty(j => j.LastFailure, failure),
                cancellationToken) > 0;
    }

    /// <summary>The job while the claim still holds: no other worker has claimed it since, which counted an attempt.</summary>
    private IQueryable<ProcessingJob> Claimed(ProcessingJob claim) => Claimed(db.ProcessingJobs, claim);

    private static IQueryable<ProcessingJob> Claimed(IQueryable<ProcessingJob> jobs, ProcessingJob claim) =>
        jobs.Where(j => j.Id == claim.Id && j.Attempts == claim.Attempts);

    /// <summary>Runs a <c>SELECT "Id" … FOR UPDATE</c>, locking the rows until the transaction ends.</summary>
    /// <returns>Whether there was a row.</returns>
    private async Task<bool> LockAsync(FormattableString select, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<Guid>(select).ToListAsync(cancellationToken)).Count > 0;
}
