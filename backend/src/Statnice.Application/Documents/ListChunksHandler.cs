using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>Use case: the admin inspects what a document was split into.</summary>
public sealed class ListChunksHandler(IDocumentRepository documents)
{
    /// <returns>The chunks in order, or <c>null</c> when there is no such document.</returns>
    public async Task<IReadOnlyList<Chunk>?> HandleAsync(Guid documentId, CancellationToken cancellationToken) =>
        await documents.FindAsync(documentId, cancellationToken) is null
            ? null
            : await documents.ListChunksAsync(documentId, cancellationToken);
}
