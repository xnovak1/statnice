using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// The persistent processing queue (L3): processing jobs wait here until a background worker claims one. A
/// claimed job is held until its lease runs out, so concurrent workers never take the same job and a job whose
/// worker died becomes claimable again.
/// </summary>
/// <remarks>
/// A claim is the job as <see cref="ClaimNextAsync"/> returned it: its id and its attempt count. Once another worker
/// has claimed the job again (the lease ran out while the first one hung), the first one's claim is lost, and the
/// calls below that take a claim do nothing for it.
/// </remarks>
public interface IProcessingJobs
{
    /// <summary>
    /// Queues a job, saved at once together with the document changes pending in the same scope (a document added
    /// with <see cref="IDocumentRepository.Add"/> or changed after <see cref="IDocumentRepository.FindForUpdateAsync"/>),
    /// so a document is never processing without its job. Then wakes a worker.
    /// </summary>
    Task EnqueueAsync(ProcessingJob job, CancellationToken cancellationToken);

    /// <summary>
    /// Claims the job that has been available the longest and that no worker holds, counting an attempt and
    /// holding it until <paramref name="leaseUntil"/>.
    /// </summary>
    /// <returns>The claimed job, or <c>null</c> when none is available.</returns>
    Task<ProcessingJob?> ClaimNextAsync(DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a finished job from the queue and, in the same transaction, saves the changes to the
    /// <paramref name="document"/> it processed (found with <see cref="IDocumentRepository.FindForUpdateAsync"/>)
    /// with its <paramref name="chunks"/>, which replace the old ones (none when it failed), so a search never sees a
    /// mix of old and new chunks. Without a document only the job is removed.
    /// </summary>
    /// <returns>
    /// What happened; nothing is saved when the document was deleted meanwhile or the claim was lost.
    /// </returns>
    Task<JobCompletion> CompleteAsync(
        ProcessingJob claim, Document? document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken);

    /// <summary>Gives a claimed job back unfinished, e.g. because the app is stopping, so a worker claims it again.</summary>
    Task ReleaseAsync(ProcessingJob claim, CancellationToken cancellationToken);

    /// <summary>
    /// Holds a job that is still running until <paramref name="leaseUntil"/>. Safe to call while the scope's other
    /// work is in progress: it does not use the scope's unit of work.
    /// </summary>
    /// <returns>Whether the claim still held.</returns>
    Task<bool> RenewLeaseAsync(ProcessingJob claim, DateTimeOffset leaseUntil, CancellationToken cancellationToken);

    /// <summary>
    /// Gives a job whose attempt failed back to the queue, claimable again from <paramref name="availableAt"/>,
    /// recording why it failed.
    /// </summary>
    /// <returns>Whether the claim still held; when it did not, nothing changed.</returns>
    Task<bool> RetryLaterAsync(
        ProcessingJob claim, DateTimeOffset availableAt, DocumentFailure? failure, CancellationToken cancellationToken);
}

/// <summary>What <see cref="IProcessingJobs.CompleteAsync"/> did.</summary>
public enum JobCompletion
{
    /// <summary>The job is gone and the document's changes are saved.</summary>
    Completed,

    /// <summary>The admin deleted the document, and with it the job, meanwhile.</summary>
    DocumentDeleted,

    /// <summary>Another worker claimed the job again meanwhile; it owns the job and the document now.</summary>
    LeaseLost,
}
