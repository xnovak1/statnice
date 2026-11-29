using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// Which documents are outdated: processed with other settings than <see cref="DocumentIndexer.CurrentSettings"/>
/// (ADR-0002). Shared by the admin's document views, the start-up warning and re-indexing.
/// </summary>
public sealed class OutdatedDocuments(IDocumentRepository documents, DocumentIndexer indexer)
{
    /// <summary>The settings documents are processed with now.</summary>
    public ProcessingSettings Current => indexer.CurrentSettings;

    /// <summary>The document as the admin sees it, with whether it is outdated.</summary>
    public AdminDocument ForAdmin(Document document) => new(document, document.IsOutdated(Current));

    /// <summary>Every outdated document, newest first.</summary>
    public async Task<IReadOnlyList<Document>> ListAsync(CancellationToken cancellationToken)
    {
        var current = Current;
        return [.. (await documents.ListAsync(topicId: null, cancellationToken)).Where(d => d.IsOutdated(current))];
    }
}
