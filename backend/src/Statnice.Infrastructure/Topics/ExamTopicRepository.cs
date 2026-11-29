using Microsoft.EntityFrameworkCore;
using Statnice.Application.Topics;
using Statnice.Domain.Topics;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Infrastructure.Topics;

internal sealed class ExamTopicRepository(StatniceDbContext db) : IExamTopicRepository
{
    public async Task<IReadOnlyList<ExamTopic>> ListAsync(CancellationToken cancellationToken) =>
        await db.ExamTopics.AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancellationToken);

    public Task<bool> NameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        db.ExamTopics.AnyAsync(t => t.Name.ToLower() == name.ToLower() && t.Id != exceptId, cancellationToken);

    public async Task AddAsync(ExamTopic topic, CancellationToken cancellationToken)
    {
        db.ExamTopics.Add(topic);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<ExamTopic?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.ExamTopics.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ExamTopic>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.ExamTopics.Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await db.ExamTopics.Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
}
