using Statnice.Domain.Documents;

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
        return content is null ? null : new DocumentFile(DocumentFiles.DownloadName(document), document.Format, content);
    }
}

/// <summary>A stored file to send, in its stored <paramref name="Format"/>; the caller disposes <see cref="Content"/>.</summary>
public sealed record DocumentFile(string FileName, DocumentFormat Format, Stream Content)
{
    public string ContentType => DocumentFiles.ContentType(Format);

    /// <summary>
    /// Whether the file is HTML. It is sanitized already, but should it be opened directly, the browser must
    /// still run it sandboxed, so that no script in it could run with the app's origin.
    /// </summary>
    public bool IsHtml => Format == DocumentFormat.Html;
}
