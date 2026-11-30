using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// The persistent processing queue (L3): processing jobs wait here until a background worker claims one. A
/// claimed job is held until its lease runs out, so concurrent workers never take the same job and a job whose
/// worker died becomes claimable again.
/// </summary>
public interface IProcessingQueue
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

    /// <summary>Removes a finished job from the queue.</summary>
    Task CompleteAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Gives a claimed job back unfinished, e.g. because the app is stopping, so a worker claims it again.</summary>
    Task ReleaseAsync(Guid jobId, CancellationToken cancellationToken);
}
