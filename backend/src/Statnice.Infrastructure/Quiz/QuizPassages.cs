using Microsoft.EntityFrameworkCore;
using Statnice.Application.Chat;
using Statnice.Application.Quiz;
using Statnice.Domain.Documents;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Quiz;

/// <summary>
/// The chunks of the ready documents for the quiz (L1): a random one (<c>ORDER BY random()</c>, of one topic's
/// documents when asked, the chunks to avoid last), a run of
/// consecutive ones by their index in the document, or those with given ids.
/// </summary>
internal sealed class QuizPassages(StatniceDbContext db) : IQuizPassages
{
    public async Task<QuizAnchor?> PickRandomAsync(Guid? topicId, IReadOnlyCollection<Guid> avoid, CancellationToken cancellationToken)
    {
        var chunks = topicId is { } id
            ? ReadyChunks().Where(c => db.Documents.Any(d => d.Id == c.DocumentId && d.Topics.Any(t => t.Id == id)))
            : ReadyChunks();
        var ids = avoid.ToList();
        return await chunks
            // Chunks to avoid sort last (false before true), so they are picked only when nothing else is left.
            .OrderBy(c => ids.Contains(c.Id))
            .ThenBy(_ => EF.Functions.Random())
            .Select(c => new QuizAnchor(c.DocumentId, c.Index, db.Chunks.Count(n => n.DocumentId == c.DocumentId)))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RetrievedPassage>> InWindowAsync(QuizPassageWindow window, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        var passages = await PassagesAsync(
            ReadyChunks().Where(c => c.DocumentId == window.DocumentId && c.Index >= window.Start && c.Index < window.Start + window.Count),
            cancellationToken);
        return [.. passages.OrderBy(p => p.Chunk.Index)];
    }

    public async Task<IReadOnlyList<RetrievedPassage>> FindAsync(IReadOnlyCollection<Guid> chunkIds, CancellationToken cancellationToken) =>
        await PassagesAsync(ReadyChunks().Where(c => chunkIds.Contains(c.Id)), cancellationToken);

    /// <summary>The chunks of ready documents only: a document being re-indexed is processing, its chunks about to be replaced.</summary>
    private IQueryable<Chunk> ReadyChunks() =>
        db.Chunks.Where(c => db.Documents.Any(d => d.Id == c.DocumentId && d.Status == DocumentStatus.Ready));

    private async Task<IReadOnlyList<RetrievedPassage>> PassagesAsync(IQueryable<Chunk> chunks, CancellationToken cancellationToken)
    {
        var found = await chunks
            .AsNoTracking()
            .Join(db.Documents, c => c.DocumentId, d => d.Id, (c, d) => new { Chunk = c, d.Name, d.Format })
            .ToListAsync(cancellationToken);
        return [.. found.Select(f => new RetrievedPassage(f.Chunk, f.Name, f.Format))];
    }
}
