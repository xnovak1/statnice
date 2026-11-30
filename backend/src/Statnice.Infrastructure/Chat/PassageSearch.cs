using Microsoft.EntityFrameworkCore;
using Pgvector;
using Statnice.Application.Chat;
using Statnice.Domain.Documents;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Chat;

/// <summary>
/// pgvector search: <c>ORDER BY embedding &lt;=&gt; query LIMIT k</c> uses the HNSW index with cosine distance
/// (ADR-0002). Only ready documents and those being re-indexed (still with their old chunks) have chunks, so every
/// result is searchable.
/// </summary>
internal sealed class PassageSearch(StatniceDbContext db) : IPassageSearch
{
    public async Task<IReadOnlyList<RetrievedPassage>> FindSimilarAsync(
        ReadOnlyMemory<float> embedding, int limit, Guid? topicId, CancellationToken cancellationToken)
    {
        var query = new Vector(embedding);
        var chunks = topicId is { } id
            ? await FindInTopicAsync(query, limit, id, cancellationToken)
            : await db.Chunks
                .FromSql($"""SELECT * FROM "Chunks" ORDER BY "Embedding" <=> {query} LIMIT {limit}""")
                .AsNoTracking()
                .ToListAsync(cancellationToken);

        var documentIds = chunks.Select(c => c.DocumentId).Distinct().ToList();
        var documents = await db.Documents
            .AsNoTracking()
            .Where(d => documentIds.Contains(d.Id))
            .Select(d => new { d.Id, d.Name, d.Format })
            .ToDictionaryAsync(d => d.Id, cancellationToken);

        return [.. chunks.Select(c => new RetrievedPassage(c, documents[c.DocumentId].Name, documents[c.DocumentId].Format))];
    }

    /// <summary>
    /// The closest chunks of the topic's documents. The HNSW index finds the nearest chunks before the topic
    /// filter runs, so it could return fewer than <paramref name="limit"/> of them; pgvector's iterative scan
    /// keeps searching the index until enough pass the filter. <c>SET LOCAL</c> needs a transaction and ends with it.
    /// </summary>
    private async Task<List<Chunk>> FindInTopicAsync(Vector query, int limit, Guid topicId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL hnsw.iterative_scan = strict_order", cancellationToken);
        var chunks = await db.Chunks
            .FromSql($"""
                SELECT c.* FROM "Chunks" c
                WHERE EXISTS (
                    SELECT 1 FROM "DocumentTopics" t WHERE t."DocumentId" = c."DocumentId" AND t."TopicId" = {topicId})
                ORDER BY c."Embedding" <=> {query}
                LIMIT {limit}
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return chunks;
    }
}
