namespace Statnice.Application.Documents;

/// <summary>
/// Use case: the admin deletes a document (F2). Its chunks and embeddings go with it, so the chatbot never
/// retrieves or cites it again, and then its stored file is removed.
/// </summary>
public sealed class DeleteDocumentHandler(IDocumentRepository documents, IFileStorage files)
{
    /// <returns>Whether there was such a document.</returns>
    public async Task<bool> HandleAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await documents.FindAsync(documentId, cancellationToken);
        if (document is null || !await documents.DeleteAsync(documentId, cancellationToken))
        {
            return false;
        }

        // The file goes after the rows: if removing it fails, the document is still out of every answer.
        await files.DeleteAsync(DocumentFiles.StorageKey(document), cancellationToken);
        // An upload not processed yet still has its original file under the staging key (L3).
        await files.DeleteAsync(DocumentFiles.StagingKey(document), cancellationToken);
        return true;
    }
}
