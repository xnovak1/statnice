using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// Use case of the background worker (L3): claims the next processing job and runs it. A <c>Process</c> job turns
/// the staged original upload into the canonical file (<see cref="DocumentFormats.ToCanonicalAsync"/>), stores that
/// and deletes the original, then extracts, chunks and embeds it through <see cref="DocumentIndexer"/>; the document
/// ends ready, or failed with the reason. A <c>Reindex</c> job rebuilds a re-indexing document's chunks from its
/// stored file with the current settings (ADR-0002), replacing the old ones in one transaction, so answers use the old
/// chunks until then; a missing or unreadable file ends it failed with <c>fileUnavailable</c>, without chunks. A job
/// whose document was deleted does nothing.
/// </summary>
/// <remarks>
/// <para>
/// Running a job again is safe: once the original is gone, the stored canonical file is indexed instead, and a
/// document that is no longer processing is left alone.
/// </para>
/// <para>
/// A claimed job holds a lease of <see cref="ProcessingOptions.Lease"/>, renewed while it runs. A failure that may
/// pass (the converter or the AI provider unavailable, a timeout, anything unexpected) sends the job back to the
/// queue with exponential back-off (<see cref="BackOff"/>); once <see cref="ProcessingOptions.MaxAttempts"/> are
/// used up the document ends failed with the last reason. An unreadable file or one without text fails at once.
/// A job claimed again after its attempts ran out (its worker kept dying) fails without another try. A worker whose
/// claim was lost to another worker meanwhile changes nothing (<see cref="IProcessingJobs"/>).
/// </para>
/// </remarks>
public sealed partial class ProcessDocumentJobHandler(
    IProcessingJobs queue,
    IDocumentRepository documents,
    IFileStorage files,
    DocumentFormats formats,
    DocumentIndexer indexer,
    TimeProvider clock,
    IOptions<ProcessingOptions> options,
    ILogger<ProcessDocumentJobHandler> logger)
{
    /// <summary>How long a job waits before its first retry; each later retry waits twice as long as the one before.</summary>
    public static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(30);

    private ProcessingOptions Options => options.Value;

    /// <summary>How long a job waits after its attempt number <paramref name="attempts"/> failed.</summary>
    public static TimeSpan BackOff(int attempts) => FirstRetryDelay * Math.Pow(2, attempts - 1);

    /// <summary>Claims the next available job and runs it: to the end, or until it fails and goes back to the queue.</summary>
    /// <returns>Whether there was a job to run.</returns>
    /// <exception cref="OperationCanceledException">The app is stopping; the job went back to the queue unfinished.</exception>
    public async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (await queue.ClaimNextAsync(now, now + Options.Lease, cancellationToken) is not { } job)
        {
            return false;
        }

        if (job.Attempts > Options.MaxAttempts)
        {
            var failure = job.LastFailure ?? DocumentFailure.ProcessingFailed;
            if (await GiveUpAsync(job, failure, cancellationToken) == JobCompletion.LeaseLost)
            {
                LogLeaseLost(job.Id, job.DocumentId, job.Kind, job.Attempts);
                return true;
            }

            LogGaveUp(job.Id, job.DocumentId, job.Kind, job.Attempts - 1, failure);
            return true;
        }

        LogStarted(job.Id, job.DocumentId, job.Kind, job.Attempts);
        JobOutcome outcome;
        try
        {
            outcome = await RunHoldingLeaseAsync(job, now + Options.Lease, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await queue.ReleaseAsync(job, CancellationToken.None);
            LogReleased(job.Id, job.DocumentId, job.Kind);
            throw;
        }
#pragma warning disable CA1031 // Any failure of one attempt sends the job back to the queue, so it is tried again.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            await RetryLaterAsync(job, exception);
            return true;
        }

        if (outcome.Result == JobResult.LeaseLost)
        {
            LogLeaseLost(job.Id, job.DocumentId, job.Kind, job.Attempts);
        }
        else
        {
            LogFinished(job.Id, job.DocumentId, job.Kind, outcome);
        }

        return true;
    }

    /// <summary>
    /// Runs the job, renewing its lease meanwhile. The renewal has stopped by the time this returns or throws, so it
    /// never extends a lease the job has already given back.
    /// </summary>
    private async Task<JobOutcome> RunHoldingLeaseAsync(ProcessingJob job, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        using var running = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var renewing = RenewLeaseAsync(job, leaseUntil, running.Token);
        try
        {
            return await RunAsync(job, cancellationToken);
        }
        finally
        {
            await running.CancelAsync();
            await renewing;
        }
    }

    /// <summary>
    /// Builds the processing document's chunks the job's way and completes the job with them; a job whose document was
    /// deleted or is no longer processing only leaves the queue.
    /// </summary>
    private async Task<JobOutcome> RunAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var document = await documents.FindForUpdateAsync(job.DocumentId, cancellationToken);
        if (document is not { Status: DocumentStatus.Processing })
        {
            await queue.CompleteAsync(job, null, [], CancellationToken.None);
            return document is null ? new(JobResult.DocumentDeleted) : new(JobResult.AlreadyProcessed, document.Status);
        }

        var chunks = job.Kind switch
        {
            ProcessingJobKind.Process => await ProcessAsync(document, cancellationToken),
            ProcessingJobKind.Reindex => await IndexStoredFileAsync(document, cancellationToken),
            _ => throw new NotSupportedException($"Processing jobs of kind {job.Kind} are not supported."),
        };
        switch (await queue.CompleteAsync(job, document, chunks, CancellationToken.None))
        {
            case JobCompletion.LeaseLost:
                return new(JobResult.LeaseLost);
            case JobCompletion.DocumentDeleted:
                // The admin deleted the document while it was processed. The delete removed the files it found, but a
                // Process job may have stored the canonical file after that; the rows go before the files, so removing
                // them now leaves nothing behind whatever the order.
                await files.DeleteAsync(DocumentFiles.StorageKey(document), CancellationToken.None);
                await files.DeleteAsync(DocumentFiles.StagingKey(document), CancellationToken.None);
                return new(JobResult.DocumentDeleted);
            default:
                return new(JobResult.Finished, document.Status, document.Failure);
        }
    }

    /// <summary>
    /// Sends the job back to the queue after a failed attempt: after the back-off, or at once when no attempts are
    /// left, so the next claim fails the document in a fresh scope (this one's changes are not saved).
    /// </summary>
    private async Task RetryLaterAsync(ProcessingJob job, Exception exception)
    {
        var failure = exception switch
        {
            PdfConversionException => DocumentFailure.ConversionFailed,
            EmbeddingFailedException => DocumentFailure.EmbeddingFailed,
            _ => (DocumentFailure?)null,
        };
        if (failure is null)
        {
            // Converter and provider failures are logged where they happen.
            LogUnexpectedFailure(exception, job.Id, job.DocumentId, job.Kind);
        }

        var now = clock.GetUtcNow();
        var availableAt = job.Attempts < Options.MaxAttempts ? now + BackOff(job.Attempts) : now;
        if (!await queue.RetryLaterAsync(job, availableAt, failure, CancellationToken.None))
        {
            LogLeaseLost(job.Id, job.DocumentId, job.Kind, job.Attempts);
            return;
        }

        LogRetrying(job.Id, job.DocumentId, job.Kind, job.Attempts, failure?.ToString() ?? "unexpected", availableAt);
    }

    /// <summary>
    /// No attempts are left: the document ends failed, without chunks (like a re-index that failed outright, so a
    /// failed document is not searched), and its staged original, never served, is deleted.
    /// </summary>
    private async Task<JobCompletion> GiveUpAsync(ProcessingJob job, DocumentFailure failure, CancellationToken cancellationToken)
    {
        var document = await documents.FindForUpdateAsync(job.DocumentId, cancellationToken);
        if (document is not { Status: DocumentStatus.Processing })
        {
            return await queue.CompleteAsync(job, null, [], CancellationToken.None);
        }

        document.MarkFailed(failure);
        var completion = await queue.CompleteAsync(job, document, [], CancellationToken.None);
        if (completion == JobCompletion.Completed && job.Kind == ProcessingJobKind.Process)
        {
            await files.DeleteAsync(DocumentFiles.StagingKey(document), CancellationToken.None);
        }

        return completion;
    }

    /// <summary>
    /// Keeps holding the job while it runs: once half the lease has passed, extends it by a whole lease. Checks the
    /// clock every poll interval, until <paramref name="cancellationToken"/> says the job is over or the claim is lost.
    /// </summary>
    private async Task RenewLeaseAsync(ProcessingJob job, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(Options.PollInterval, cancellationToken);
                var now = clock.GetUtcNow();
                if (now >= leaseUntil - (Options.Lease / 2))
                {
                    leaseUntil = now + Options.Lease;
                    if (!await queue.RenewLeaseAsync(job, leaseUntil, cancellationToken))
                    {
                        // Another worker has taken the job over; finishing it will change nothing.
                        return;
                    }

                    LogLeaseRenewed(job.Id, job.DocumentId, leaseUntil);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
#pragma warning disable CA1031 // A failed renewal must not fail the job; the lease simply runs out.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogLeaseRenewalFailed(exception, job.Id, job.DocumentId);
        }
    }

    /// <summary>
    /// A <c>Process</c> job: from the staged original, or, when an earlier run already stored the canonical file and was
    /// interrupted before it finished, from that.
    /// </summary>
    private async Task<IReadOnlyCollection<Chunk>> ProcessAsync(Document document, CancellationToken cancellationToken) =>
        await ReadAsync(DocumentFiles.StagingKey(document), cancellationToken) is { } original
            ? await IndexOriginalAsync(document, original, cancellationToken)
            : await IndexStoredFileAsync(document, cancellationToken);

    /// <summary>
    /// Makes the canonical file from the staged original, stores it in place of the original and indexes it; an
    /// unusable original fails the document, and nothing of it is kept.
    /// </summary>
    private async Task<IReadOnlyCollection<Chunk>> IndexOriginalAsync(
        Document document, byte[] original, CancellationToken cancellationToken)
    {
        var stagingKey = DocumentFiles.StagingKey(document);
        byte[] canonical;
        IReadOnlyList<TextBlock> blocks;
        try
        {
            canonical = await formats.ToCanonicalAsync(document, original, cancellationToken);
            // Extracting also checks the file can be read, before anything of it is kept.
            blocks = formats.Extract(document.Format, canonical);
        }
        catch (UnreadableDocumentException)
        {
            document.MarkFailed(DocumentFormats.Unreadable(document.OriginalFormat));
            await files.DeleteAsync(stagingKey, cancellationToken);
            return [];
        }
        catch (PdfConversionException exception)
        {
            // The original stays staged for the next attempt.
            LogConversionFailed(exception, document.Id);
            throw;
        }

        using (var stream = new MemoryStream(canonical, writable: false))
        {
            await files.SaveAsync(DocumentFiles.StorageKey(document), stream, cancellationToken);
        }

        await files.DeleteAsync(stagingKey, cancellationToken);
        document.RecordStoredFile(canonical.Length);
        return await indexer.IndexAsync(document, blocks, cancellationToken);
    }

    /// <summary>Indexes the stored canonical file; a missing or unreadable one fails the document with <c>fileUnavailable</c>.</summary>
    private async Task<IReadOnlyCollection<Chunk>> IndexStoredFileAsync(Document document, CancellationToken cancellationToken)
    {
        IReadOnlyList<TextBlock> blocks;
        try
        {
            var stored = await ReadAsync(DocumentFiles.StorageKey(document), cancellationToken)
                ?? throw new FileNotFoundException($"The stored file of document {document.Id} is missing.");
            blocks = formats.Extract(document.Format, stored);
            document.RecordStoredFile(stored.Length);
        }
        catch (Exception exception) when (exception is UnreadableDocumentException or IOException)
        {
            LogFileUnavailable(exception, document.Id);
            document.MarkFailed(DocumentFailure.FileUnavailable);
            return [];
        }

        return await indexer.IndexAsync(document, blocks, cancellationToken);
    }

    private async Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        await using var content = await files.OpenReadAsync(key, cancellationToken);
        if (content is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    /// <summary>How a run of a job ended.</summary>
    private enum JobResult
    {
        /// <summary>The document is ready or failed.</summary>
        Finished,

        DocumentDeleted,

        /// <summary>The document was not processing, e.g. a job run again after it had finished.</summary>
        AlreadyProcessed,

        LeaseLost,
    }

    /// <summary>What a run of a job did, written to the log as an outcome code with the document's status; never its text.</summary>
    private sealed record JobOutcome(JobResult Result, DocumentStatus? Status = null, DocumentFailure? Failure = null)
    {
        public override string ToString() => Result switch
        {
            JobResult.Finished when Failure is { } failure => $"{Status} ({failure})",
            JobResult.Finished => $"{Status}",
            JobResult.DocumentDeleted => "documentDeleted",
            JobResult.AlreadyProcessed => $"alreadyProcessed ({Status})",
            _ => "leaseLost",
        };
    }

    [LoggerMessage(LogLevel.Information, "Processing job {JobId} for document {DocumentId} started: {Kind}, attempt {Attempt}")]
    private partial void LogStarted(Guid jobId, Guid documentId, ProcessingJobKind kind, int attempt);

    [LoggerMessage(LogLevel.Information, "Processing job {JobId} for document {DocumentId} finished: {Kind}, {Outcome}")]
    private partial void LogFinished(Guid jobId, Guid documentId, ProcessingJobKind kind, JobOutcome outcome);

    [LoggerMessage(LogLevel.Warning, "Processing job {JobId} for document {DocumentId} lost its lease to another worker, which runs it now; its results are discarded: {Kind}, attempt {Attempt}")]
    private partial void LogLeaseLost(Guid jobId, Guid documentId, ProcessingJobKind kind, int attempt);

    [LoggerMessage(LogLevel.Information, "Processing job {JobId} for document {DocumentId} was interrupted and goes back to the queue: {Kind}")]
    private partial void LogReleased(Guid jobId, Guid documentId, ProcessingJobKind kind);

    [LoggerMessage(LogLevel.Warning, "Processing job {JobId} for document {DocumentId} failed and goes back to the queue: {Kind}, attempt {Attempt}, {Failure}, available at {AvailableAt}")]
    private partial void LogRetrying(Guid jobId, Guid documentId, ProcessingJobKind kind, int attempt, string failure, DateTimeOffset availableAt);

    [LoggerMessage(LogLevel.Error, "Processing job {JobId} for document {DocumentId} failed after {Attempts} attempts: {Kind}, Failed ({Failure})")]
    private partial void LogGaveUp(Guid jobId, Guid documentId, ProcessingJobKind kind, int attempts, DocumentFailure failure);

    [LoggerMessage(LogLevel.Error, "Processing job {JobId} for document {DocumentId} failed unexpectedly: {Kind}")]
    private partial void LogUnexpectedFailure(Exception exception, Guid jobId, Guid documentId, ProcessingJobKind kind);

    [LoggerMessage(LogLevel.Debug, "Processing job {JobId} for document {DocumentId} is still running; its lease was renewed until {LeaseUntil}")]
    private partial void LogLeaseRenewed(Guid jobId, Guid documentId, DateTimeOffset leaseUntil);

    [LoggerMessage(LogLevel.Warning, "Renewing the lease of processing job {JobId} for document {DocumentId} failed")]
    private partial void LogLeaseRenewalFailed(Exception exception, Guid jobId, Guid documentId);

    [LoggerMessage(LogLevel.Error, "The stored file of document {DocumentId} could not be read")]
    private partial void LogFileUnavailable(Exception exception, Guid documentId);

    [LoggerMessage(LogLevel.Error, "Converting the file of document {DocumentId} to PDF failed")]
    private partial void LogConversionFailed(Exception exception, Guid documentId);
}
