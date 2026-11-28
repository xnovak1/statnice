using Microsoft.EntityFrameworkCore;
using Statnice.Application.Documents;
using Statnice.Domain.Documents;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Documents;

internal sealed class DocumentRepository(StatniceDbContext db) : IDocumentRepository
{
    public async Task AddAsync(Document document, CancellationToken cancellationToken)
    {
        db.Documents.Add(document);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveProcessedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken)
    {
        db.Chunks.AddRange(chunks);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Document>> ListAsync(CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking().OrderByDescending(d => d.UploadedAt).ToListAsync(cancellationToken);

    public Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Documents.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Chunk>> ListChunksAsync(Guid documentId, CancellationToken cancellationToken) =>
        await db.Chunks.AsNoTracking().Where(c => c.DocumentId == documentId).OrderBy(c => c.Index).ToListAsync(cancellationToken);
}
