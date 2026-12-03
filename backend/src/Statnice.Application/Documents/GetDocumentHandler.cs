using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>Use case: anyone opens a document in the viewer (F3, F4), which shows its details.</summary>
public sealed class GetDocumentHandler(IDocumentRepository documents, IFileStorage files)
{
    /// <returns>The document with its topics, or <c>null</c> when there is no such document.</returns>
    public async Task<DocumentDetails?> HandleAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await documents.FindAsync(documentId, cancellationToken);
        if (document is null)
        {
            return null;
        }

        await using var file = await DocumentFiles.OpenServableAsync(document, files, cancellationToken);
        return new DocumentDetails(document, file is not null);
    }
}

/// <summary>
/// A document for the viewer, and whether its file can be opened and downloaded: a ready document's, or that of one
/// being processed again (re-indexed) whose stored file is still there; never before processing has stored it.
/// </summary>
public sealed record DocumentDetails(Document Document, bool FileAvailable);
