using Microsoft.Extensions.Logging;
using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>
/// Use case: the admin re-indexes the outdated documents (ADR-0002). Each one's stored file is processed
/// again with the current settings, replacing its chunks and recorded settings, without a new upload.
/// A document that fails ends failed with the reason and without chunks; the others are still re-indexed.
/// A change of embedding dimension is not covered: it needs a migration.
/// </summary>
public sealed partial class ReindexDocumentsHandler(
    IDocumentRepository documents,
    IFileStorage files,
    DocumentIndexer indexer,
    OutdatedDocuments outdatedDocuments,
    ILogger<ReindexDocumentsHandler> logger)
{
    public async Task<ReindexResult> HandleAsync(CancellationToken cancellationToken)
    {
        var current = outdatedDocuments.Current;
        var outdated = await outdatedDocuments.ListAsync(cancellationToken);
        int reindexed = 0, failed = 0;
        foreach (var listed in outdated)
        {
            var document = await documents.FindForUpdateAsync(listed.Id, cancellationToken);
            if (document is null || !document.IsOutdated(current))
            {
                // Deleted or re-indexed by someone else in the meantime.
                continue;
            }

            var chunks = await ReindexAsync(document, cancellationToken);
            await documents.SaveReindexedAsync(document, chunks, cancellationToken);
            LogReindexed(document.Id, document.Status, chunks.Count);
            if (document.Status == DocumentStatus.Ready)
            {
                reindexed++;
            }
            else
            {
                failed++;
            }
        }

        return new ReindexResult(reindexed, failed);
    }

    private async Task<IReadOnlyCollection<Chunk>> ReindexAsync(Document document, CancellationToken cancellationToken)
    {
        document.StartReindexing();
        IReadOnlyList<TextBlock> blocks;
        try
        {
            blocks = indexer.Extract(document.Format, await ReadAsync(document, cancellationToken));
        }
        catch (Exception exception) when (exception is UnreadableDocumentException or IOException)
        {
            LogFileUnavailable(exception, document.Id);
            document.MarkFailed(DocumentFailure.FileUnavailable);
            return [];
        }

        try
        {
            return await indexer.IndexAsync(document, blocks, cancellationToken);
        }
        catch (EmbeddingFailedException)
        {
            document.MarkFailed(DocumentFailure.EmbeddingFailed);
            return [];
        }
    }

    private async Task<byte[]> ReadAsync(Document document, CancellationToken cancellationToken)
    {
        await using var content = await files.OpenReadAsync(DocumentFiles.StorageKey(document), cancellationToken)
            ?? throw new FileNotFoundException($"The stored file of document {document.Id} is missing.");
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    [LoggerMessage(LogLevel.Information, "Re-indexed document {DocumentId}: {Status} with {ChunkCount} chunks")]
    private partial void LogReindexed(Guid documentId, DocumentStatus status, int chunkCount);

    [LoggerMessage(LogLevel.Error, "The stored file of document {DocumentId} could not be read for re-indexing")]
    private partial void LogFileUnavailable(Exception exception, Guid documentId);
}

/// <summary>How many outdated documents were re-indexed, and how many failed.</summary>
public sealed record ReindexResult(int Reindexed, int Failed);
