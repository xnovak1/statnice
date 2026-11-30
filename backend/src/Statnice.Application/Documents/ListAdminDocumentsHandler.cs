using Statnice.Application.Documents.Processing;

namespace Statnice.Application.Documents;

/// <summary>Use case: the admin lists every document with its processing details (F2, ADR-0002).</summary>
public sealed class ListAdminDocumentsHandler(IDocumentRepository documents, OutdatedDocuments outdated)
{
    public async Task<IReadOnlyList<AdminDocument>> HandleAsync(CancellationToken cancellationToken) =>
        [.. (await documents.ListAsync(topicId: null, cancellationToken)).Select(outdated.ForAdmin)];
}
