using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>Use case: anyone lists the documents (F3).</summary>
public sealed class ListDocumentsHandler(IDocumentRepository documents)
{
    public Task<IReadOnlyList<Document>> HandleAsync(CancellationToken cancellationToken) =>
        documents.ListAsync(cancellationToken);
}
