using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>
/// Use case: the admin re-indexes the outdated documents (ADR-0002). Each one becomes processing and gets a
/// <see cref="ProcessingJobKind.Reindex"/> job in the processing queue (L3); the background worker rebuilds it from
/// its stored file (<see cref="ProcessDocumentJobHandler"/>). Its old chunks stay searchable until then.
/// A change of embedding dimension is not covered: it needs a migration.
/// </summary>
public sealed class ReindexDocumentsHandler(
    IDocumentRepository documents,
    IProcessingQueue queue,
    OutdatedDocuments outdatedDocuments,
    TimeProvider clock)
{
    /// <returns>How many documents were queued for re-indexing.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var current = outdatedDocuments.Current;
        var outdated = await outdatedDocuments.ListAsync(cancellationToken);
        var queued = 0;
        foreach (var listed in outdated)
        {
            var document = await documents.FindForUpdateAsync(listed.Id, cancellationToken);
            if (document is null || !document.IsOutdated(current))
            {
                // Deleted or queued by someone else in the meantime.
                continue;
            }

            document.StartReindexing();
            // Saves the document as processing together with its job.
            await queue.EnqueueAsync(ProcessingJob.Reindex(document, clock.GetUtcNow()), cancellationToken);
            queued++;
        }

        return queued;
    }
}
