using Microsoft.Extensions.Logging;
using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// Use case of the background worker (L3): claims the next processing job and runs it. A <c>Process</c> job turns
/// the staged original upload into the canonical file (a Word file converted to PDF, an HTML file sanitized),
/// stores that and deletes the original, then extracts, chunks and embeds it through <see cref="DocumentIndexer"/>;
/// the document ends ready, or failed with the reason. A <c>Reindex</c> job rebuilds a re-indexing document's chunks
/// from its stored file with the current settings (ADR-0002), replacing the old ones in one transaction, so answers use
/// the old chunks until then; a missing or unreadable file ends it failed with <c>fileUnavailable</c>, without chunks.
/// A job whose document was deleted does nothing.
/// </summary>
/// <remarks>
/// Running a job again is safe: once the original is gone, the stored canonical file is indexed instead, and a
/// document that is no longer processing is left alone.
/// </remarks>
public sealed partial class ProcessDocumentJobHandler(
    IProcessingQueue queue,
    IDocumentRepository documents,
    IFileStorage files,
    IHtmlTextExtractor htmlTextExtractor,
    IPdfConverter pdfConverter,
    DocumentIndexer indexer,
    TimeProvider clock,
    ILogger<ProcessDocumentJobHandler> logger)
{
    /// <summary>How long a worker holds a claimed job; a job whose worker died is claimable again after it.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    /// <summary>Claims the next available job and runs it to the end.</summary>
    /// <returns>Whether there was a job to run.</returns>
    /// <exception cref="OperationCanceledException">The app is stopping; the job went back to the queue unfinished.</exception>
    public async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (await queue.ClaimNextAsync(now, now + Lease, cancellationToken) is not { } job)
        {
            return false;
        }

        LogStarted(job.Id, job.DocumentId, job.Kind, job.Attempts);
        string outcome;
        try
        {
            outcome = job.Kind switch
            {
                ProcessingJobKind.Process => await ProcessAsync(job, cancellationToken),
                ProcessingJobKind.Reindex => await ReindexAsync(job, cancellationToken),
                _ => throw new NotSupportedException($"Processing jobs of kind {job.Kind} are not supported."),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await queue.ReleaseAsync(job.Id, CancellationToken.None);
            LogReleased(job.Id, job.DocumentId, job.Kind);
            throw;
        }

        await queue.CompleteAsync(job.Id, CancellationToken.None);
        LogFinished(job.Id, job.DocumentId, job.Kind, outcome);
        return true;
    }

    /// <returns>The outcome for the log: the document's status and failure, or why nothing was done.</returns>
    private async Task<string> ProcessAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var document = await documents.FindForUpdateAsync(job.DocumentId, cancellationToken);
        if (document is null)
        {
            return "documentDeleted";
        }

        if (document.Status != DocumentStatus.Processing)
        {
            return $"alreadyProcessed ({document.Status})";
        }

        var chunks = await StoreAndIndexAsync(document, cancellationToken);
        if (!await documents.SaveProcessedAsync(document, chunks, cancellationToken))
        {
            // The admin deleted the document while it was processed. The delete removed the files it found, but this
            // job may have stored the canonical file after that; the rows go before the files, so removing them now
            // leaves nothing behind whatever the order.
            await files.DeleteAsync(DocumentFiles.StorageKey(document), CancellationToken.None);
            await files.DeleteAsync(DocumentFiles.StagingKey(document), CancellationToken.None);
            return "documentDeleted";
        }

        return document.Failure is { } failure ? $"{document.Status} ({failure})" : document.Status.ToString();
    }

    private async Task<string> ReindexAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var document = await documents.FindForUpdateAsync(job.DocumentId, cancellationToken);
        if (document is null)
        {
            return "documentDeleted";
        }

        if (document.Status != DocumentStatus.Processing)
        {
            return $"alreadyProcessed ({document.Status})";
        }

        var chunks = await RebuildAsync(document, cancellationToken);
        await documents.SaveReindexedAsync(document, chunks, cancellationToken);
        return document.Failure is { } failure ? $"{document.Status} ({failure})" : document.Status.ToString();
    }

    private async Task<IReadOnlyCollection<Chunk>> RebuildAsync(Document document, CancellationToken cancellationToken)
    {
        IReadOnlyList<TextBlock> blocks;
        try
        {
            var stored = await ReadAsync(DocumentFiles.StorageKey(document), cancellationToken)
                ?? throw new FileNotFoundException($"The stored file of document {document.Id} is missing.");
            blocks = indexer.Extract(document.Format, stored);
        }
        catch (Exception exception) when (exception is UnreadableDocumentException or IOException)
        {
            LogFileUnavailable(exception, document.Id);
            document.MarkFailed(DocumentFailure.FileUnavailable);
            return [];
        }

        return await indexer.IndexAsync(document, blocks, cancellationToken);
    }

    private async Task<IReadOnlyCollection<Chunk>> StoreAndIndexAsync(Document document, CancellationToken cancellationToken)
    {
        var stagingKey = DocumentFiles.StagingKey(document);
        var storageKey = DocumentFiles.StorageKey(document);
        byte[] canonical;
        IReadOnlyList<TextBlock> blocks;
        if (await ReadAsync(stagingKey, cancellationToken) is { } original)
        {
            try
            {
                canonical = await ToCanonicalAsync(document, original, cancellationToken);
                // Extracting also checks the file can be read, before anything of it is kept.
                blocks = indexer.Extract(document.Format, canonical);
            }
            catch (UnreadableDocumentException)
            {
                return await FailAsync(document, Unreadable(document), stagingKey, cancellationToken);
            }
            catch (PdfConversionException exception)
            {
                LogConversionFailed(exception, document.Id);
                return await FailAsync(document, DocumentFailure.ConversionFailed, stagingKey, cancellationToken);
            }

            using (var stream = new MemoryStream(canonical, writable: false))
            {
                await files.SaveAsync(storageKey, stream, cancellationToken);
            }

            await files.DeleteAsync(stagingKey, cancellationToken);
        }
        else if (await ReadAsync(storageKey, cancellationToken) is { } stored)
        {
            // An earlier run stored the canonical file and was interrupted before it finished.
            canonical = stored;
            try
            {
                blocks = indexer.Extract(document.Format, canonical);
            }
            catch (UnreadableDocumentException)
            {
                document.MarkFailed(DocumentFailure.FileUnavailable);
                return [];
            }
        }
        else
        {
            document.MarkFailed(DocumentFailure.FileUnavailable);
            return [];
        }

        document.RecordStoredFile(canonical.Length);
        return await indexer.IndexAsync(document, blocks, cancellationToken);
    }

    private async Task<byte[]> ToCanonicalAsync(Document document, byte[] original, CancellationToken cancellationToken) =>
        document.OriginalFormat switch
        {
            DocumentFormat.Word => await pdfConverter.ConvertAsync(original, document.Name, cancellationToken),
            // Only the sanitized file is stored, so what visitors open or download has no active content.
            DocumentFormat.Html => htmlTextExtractor.Sanitize(original),
            _ => original,
        };

    /// <summary>The file was unusable: nothing of it is kept.</summary>
    private async Task<IReadOnlyCollection<Chunk>> FailAsync(
        Document document, DocumentFailure failure, string stagingKey, CancellationToken cancellationToken)
    {
        document.MarkFailed(failure);
        await files.DeleteAsync(stagingKey, cancellationToken);
        return [];
    }

    private static DocumentFailure Unreadable(Document document) => document.OriginalFormat switch
    {
        DocumentFormat.Word => DocumentFailure.InvalidWord,
        DocumentFormat.Html => DocumentFailure.InvalidHtml,
        _ => DocumentFailure.InvalidPdf,
    };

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

    [LoggerMessage(LogLevel.Information, "Processing job {JobId} for document {DocumentId} started: {Kind}, attempt {Attempt}")]
    private partial void LogStarted(Guid jobId, Guid documentId, ProcessingJobKind kind, int attempt);

    [LoggerMessage(LogLevel.Information, "Processing job {JobId} for document {DocumentId} finished: {Kind}, {Outcome}")]
    private partial void LogFinished(Guid jobId, Guid documentId, ProcessingJobKind kind, string outcome);

    [LoggerMessage(LogLevel.Information, "Processing job {JobId} for document {DocumentId} was interrupted and goes back to the queue: {Kind}")]
    private partial void LogReleased(Guid jobId, Guid documentId, ProcessingJobKind kind);

    [LoggerMessage(LogLevel.Error, "The stored file of document {DocumentId} could not be read for re-indexing")]
    private partial void LogFileUnavailable(Exception exception, Guid documentId);

    [LoggerMessage(LogLevel.Error, "Converting the file of document {DocumentId} to PDF failed")]
    private partial void LogConversionFailed(Exception exception, Guid documentId);
}
