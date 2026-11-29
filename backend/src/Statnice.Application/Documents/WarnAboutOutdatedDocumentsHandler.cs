using Microsoft.Extensions.Logging;
using Statnice.Application.Documents.Processing;

namespace Statnice.Application.Documents;

/// <summary>
/// Use case: at startup, warn when documents were processed with other settings than the current ones
/// (ADR-0002), so that a configuration change does not go unnoticed. The admin re-indexes them.
/// </summary>
public sealed partial class WarnAboutOutdatedDocumentsHandler(
    IDocumentRepository documents, DocumentIndexer indexer, ILogger<WarnAboutOutdatedDocumentsHandler> logger)
{
    /// <returns>How many documents are outdated.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var current = indexer.CurrentSettings;
        var outdated = (await documents.ListAsync(topicId: null, cancellationToken)).Count(d => d.IsOutdated(current));
        if (outdated > 0)
        {
            LogOutdated(outdated, current.EmbeddingModel, current.ChunkLength, current.ChunkOverlap);
        }

        return outdated;
    }

    [LoggerMessage(
        LogLevel.Warning,
        "{Count} documents are outdated: they were processed with other settings than the current embedding model "
        + "{EmbeddingModel}, chunk length {ChunkLength} and overlap {ChunkOverlap}. Re-index them on the admin documents page.")]
    private partial void LogOutdated(int count, string embeddingModel, int chunkLength, int chunkOverlap);
}
