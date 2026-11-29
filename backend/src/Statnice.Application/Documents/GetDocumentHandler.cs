using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>Use case: anyone opens a document in the viewer (F3, F4), which shows its details.</summary>
public sealed class GetDocumentHandler(IDocumentRepository documents)
{
    /// <returns>The document with its topics, or <c>null</c> when there is no such document.</returns>
    public Task<Document?> HandleAsync(Guid documentId, CancellationToken cancellationToken) =>
        documents.FindAsync(documentId, cancellationToken);
}
