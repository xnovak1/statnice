using Microsoft.EntityFrameworkCore;
using Pgvector;
using Statnice.Application.Chat;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Chat;

/// <summary>
/// pgvector search: <c>ORDER BY embedding &lt;=&gt; query LIMIT k</c> uses the HNSW index with cosine distance
/// (ADR-0002). Only ready documents have chunks, so every result is searchable.
/// </summary>
internal sealed class PassageSearch(StatniceDbContext db) : IPassageSearch
{
    public async Task<IReadOnlyList<RetrievedPassage>> FindSimilarAsync(
        ReadOnlyMemory<float> embedding, int limit, CancellationToken cancellationToken)
    {
        var query = new Vector(embedding);
        var chunks = await db.Chunks
            .FromSql($"""SELECT * FROM "Chunks" ORDER BY "Embedding" <=> {query} LIMIT {limit}""")
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var documentIds = chunks.Select(c => c.DocumentId).Distinct().ToList();
        var names = await db.Documents
            .AsNoTracking()
            .Where(d => documentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken);

        return [.. chunks.Select(c => new RetrievedPassage(c, names[c.DocumentId]))];
    }
}
