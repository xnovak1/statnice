namespace Statnice.Domain.Documents;

/// <summary>
/// A processing job: a unit of work in the persistent processing queue (L3) that turns one document's file
/// into searchable chunks in the background. A worker claims it for a while (<see cref="LeaseUntil"/>), so no
/// other worker takes it at the same time, and it leaves the queue once done.
/// </summary>
public sealed class ProcessingJob
{
    private ProcessingJob(Guid id, Guid documentId, ProcessingJobKind kind, DateTimeOffset availableAt)
    {
        Id = id;
        DocumentId = documentId;
        Kind = kind;
        AvailableAt = availableAt;
    }

    public Guid Id { get; private set; }

    /// <summary>The document to process; deleting it removes the job.</summary>
    public Guid DocumentId { get; private set; }

    public ProcessingJobKind Kind { get; private set; }

    /// <summary>How many times a worker has claimed the job.</summary>
    public int Attempts { get; private set; }

    /// <summary>When a worker may claim the job, at the earliest.</summary>
    public DateTimeOffset AvailableAt { get; private set; }

    /// <summary>Until when the worker that claimed the job holds it; <c>null</c> while nobody does.</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>Why the last attempt failed, when it did.</summary>
    public DocumentFailure? LastFailure { get; private set; }

    /// <summary>A job that processes a newly uploaded document from its staged original file.</summary>
    public static ProcessingJob Process(Document document, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new ProcessingJob(Guid.CreateVersion7(now), document.Id, ProcessingJobKind.Process, now);
    }

    /// <summary>
    /// A job that rebuilds a document's chunks from its stored file with the current settings (ADR-0002); the
    /// document must be re-indexing (<see cref="Document.StartReindexing"/>).
    /// </summary>
    public static ProcessingJob Reindex(Document document, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new ProcessingJob(Guid.CreateVersion7(now), document.Id, ProcessingJobKind.Reindex, now);
    }

    /// <summary>A worker takes the job, holding it until <paramref name="leaseUntil"/>; this counts an attempt.</summary>
    public void Claim(DateTimeOffset leaseUntil)
    {
        Attempts++;
        LeaseUntil = leaseUntil;
    }

    /// <summary>The worker still runs the job and holds it for longer, so no other worker takes it meanwhile.</summary>
    public void RenewLease(DateTimeOffset leaseUntil) => LeaseUntil = leaseUntil;

    /// <summary>The worker gives the job back unfinished, so another claim can take it at once.</summary>
    public void Release() => LeaseUntil = null;

    /// <summary>
    /// The attempt failed for a reason that may pass (e.g. the converter or the AI provider was unavailable): the
    /// job goes back to the queue and can be claimed again from <paramref name="availableAt"/>.
    /// </summary>
    /// <param name="availableAt">When a worker may claim the job again, at the earliest.</param>
    /// <param name="failure">Why the attempt failed; the document fails with it once no attempts are left.</param>
    public void RetryLater(DateTimeOffset availableAt, DocumentFailure? failure)
    {
        AvailableAt = availableAt;
        LeaseUntil = null;
        LastFailure = failure;
    }
}

public enum ProcessingJobKind
{
    /// <summary>Process a newly uploaded document: convert or sanitize the original, store it, then index it.</summary>
    Process,

    /// <summary>Rebuild a ready document's chunks from its stored file with the current settings (ADR-0002).</summary>
    Reindex,
}
