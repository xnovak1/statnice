using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>Use case: anyone lists the documents, all of them or those of one exam topic (F3, F6).</summary>
public sealed class ListDocumentsHandler(IDocumentRepository documents)
{
    public Task<IReadOnlyList<Document>> HandleAsync(Guid? topicId, CancellationToken cancellationToken) =>
        documents.ListAsync(topicId, cancellationToken);
}
