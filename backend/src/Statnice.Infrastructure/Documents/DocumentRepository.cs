using Microsoft.EntityFrameworkCore;
using Statnice.Application.Documents;
using Statnice.Domain.Documents;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Documents;

internal sealed class DocumentRepository(StatniceDbContext db) : IDocumentRepository
{
    // Saved by ProcessingQueue.EnqueueAsync, in the same SaveChanges as the document's processing job.
    public void Add(Document document) => db.Documents.Add(document);

    public Task<bool> SaveProcessedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken) =>
        SaveWithChunksAsync(document, chunks, replaceChunks: false, cancellationToken);

    public Task<bool> SaveReindexedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken) =>
        SaveWithChunksAsync(document, chunks, replaceChunks: true, cancellationToken);

    /// <summary>
    /// Saves the document's changes and adds its chunks (after deleting its old ones when <paramref name="replaceChunks"/>)
    /// in one transaction, unless the document was deleted meanwhile.
    /// </summary>
    private async Task<bool> SaveWithChunksAsync(
        Document document, IReadOnlyCollection<Chunk> chunks, bool replaceChunks, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Locking the row makes a concurrent delete wait for this save, or this save see the delete.
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM \"Documents\" WHERE \"Id\" = {document.Id} FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (locked.Count == 0)
        {
            db.ChangeTracker.Clear();
            return false;
        }

        if (replaceChunks)
        {
            await db.Chunks.Where(c => c.DocumentId == document.Id).ExecuteDeleteAsync(cancellationToken);
        }

        db.Chunks.AddRange(chunks);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<Document>> ListAsync(Guid? topicId, CancellationToken cancellationToken) =>
        await WithTopics(db.Documents.AsNoTracking())
            .Where(d => topicId == null || d.Topics.Any(t => t.Id == topicId))
            .OrderByDescending(d => d.UploadedAt)
            .ToListAsync(cancellationToken);

    public Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        WithTopics(db.Documents.AsNoTracking()).SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<Document?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        db.Documents.Include(d => d.Topics).SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    // The database cascades the delete to the document's chunks and topic links.
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Documents.Where(d => d.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<IReadOnlyList<Chunk>> ListChunksAsync(Guid documentId, CancellationToken cancellationToken) =>
        await db.Chunks.AsNoTracking().Where(c => c.DocumentId == documentId).OrderBy(c => c.Index).ToListAsync(cancellationToken);

    /// <summary>Loads the documents' topics ordered by name, like the topic list.</summary>
    private static IQueryable<Document> WithTopics(IQueryable<Document> documents) =>
        documents.Include(d => d.Topics.OrderBy(t => t.Name)).AsSplitQuery();
}
