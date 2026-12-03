using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>
/// Use case: anyone downloads a document's file (F3). Only its canonical file is served, once processing has stored
/// it (<see cref="DocumentFiles.OpenServableAsync"/>): never the staged original upload (L3).
/// </summary>
public sealed class GetDocumentFileHandler(IDocumentRepository documents, IFileStorage files)
{
    public async Task<DocumentFileResult> HandleAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await documents.FindAsync(documentId, cancellationToken);
        if (document is null)
        {
            return new DocumentFileResult.NotFound();
        }

        return await DocumentFiles.OpenServableAsync(document, files, cancellationToken) is { } content
            ? new DocumentFileResult.Found(new DocumentFile(DocumentFiles.DownloadName(document), document.Format, content))
            : document.Status == DocumentStatus.Ready ? new DocumentFileResult.NotFound() : new DocumentFileResult.NotReady();
    }
}

public abstract record DocumentFileResult
{
    private DocumentFileResult()
    {
    }

    public sealed record Found(DocumentFile File) : DocumentFileResult;

    /// <summary>There is no such document (or its file is gone).</summary>
    public sealed record NotFound : DocumentFileResult;

    /// <summary>Processing has not stored the document's file yet, or processing failed: it has no file to serve.</summary>
    public sealed record NotReady : DocumentFileResult;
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
