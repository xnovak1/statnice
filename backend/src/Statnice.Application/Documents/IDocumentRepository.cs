using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

public interface IDocumentRepository
{
    /// <summary>
    /// Adds a newly uploaded document, saved together with its processing job by
    /// <see cref="Processing.IProcessingQueue.EnqueueAsync"/>.
    /// </summary>
    void Add(Document document);

    /// <summary>Saves a document's changed status together with the chunks it was split into.</summary>
    /// <returns><c>false</c>, saving nothing, when the document was deleted meanwhile.</returns>
    Task<bool> SaveProcessedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a re-indexed document's changed status and replaces its chunks with the given ones (none
    /// when it failed), at once, so a search never sees a mix of old and new chunks.
    /// </summary>
    /// <returns><c>false</c>, saving nothing, when the document was deleted meanwhile.</returns>
    Task<bool> SaveReindexedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken);

    /// <summary>All documents with their topics, newest first; only those of one topic when it is given.</summary>
    Task<IReadOnlyList<Document>> ListAsync(Guid? topicId, CancellationToken cancellationToken);

    /// <summary>A document with its topics, as stored.</summary>
    Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A document with its topics to change: <see cref="SaveAsync"/> stores the changes.</summary>
    Task<Document?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Stores the changes to documents found with <see cref="FindForUpdateAsync"/>.</summary>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Deletes a document with its chunks and topic links.</summary>
    /// <returns>Whether there was such a document.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A document's chunks in order.</summary>
    Task<IReadOnlyList<Chunk>> ListChunksAsync(Guid documentId, CancellationToken cancellationToken);
}
