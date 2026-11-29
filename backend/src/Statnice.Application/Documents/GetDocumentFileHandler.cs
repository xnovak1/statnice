namespace Statnice.Application.Documents;

/// <summary>Use case: anyone downloads a document's file (F3).</summary>
public sealed class GetDocumentFileHandler(IDocumentRepository documents, IFileStorage files)
{
    /// <returns>The file, or <c>null</c> when there is no such document.</returns>
    public async Task<DocumentFile?> HandleAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await documents.FindAsync(documentId, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var content = await files.OpenReadAsync(DocumentFiles.StorageKey(document), cancellationToken);
        return content is null ? null : new DocumentFile(DocumentFiles.DownloadName(document), DocumentFiles.ContentType(document.Format), content);
    }
}

/// <summary>A stored file to send; the caller disposes <see cref="Content"/>.</summary>
public sealed record DocumentFile(string FileName, string ContentType, Stream Content);
