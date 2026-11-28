using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

public interface IDocumentRepository
{
    /// <summary>Saves a newly uploaded document.</summary>
    Task AddAsync(Document document, CancellationToken cancellationToken);

    /// <summary>Saves a document's changed status together with the chunks it was split into.</summary>
    Task SaveProcessedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken);

    /// <summary>All documents, newest first.</summary>
    Task<IReadOnlyList<Document>> ListAsync(CancellationToken cancellationToken);

    Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A document's chunks in order.</summary>
    Task<IReadOnlyList<Chunk>> ListChunksAsync(Guid documentId, CancellationToken cancellationToken);
}
