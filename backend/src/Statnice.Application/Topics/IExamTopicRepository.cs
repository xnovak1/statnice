using Statnice.Domain.Topics;

namespace Statnice.Application.Topics;

public interface IExamTopicRepository
{
    /// <summary>All topics, ordered by name.</summary>
    Task<IReadOnlyList<ExamTopic>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Whether there is a topic with the id, e.g. the one to limit a question to.</summary>
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether another topic than <paramref name="exceptId"/> has the name, ignoring case.</summary>
    Task<bool> NameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken);

    Task AddAsync(ExamTopic topic, CancellationToken cancellationToken);

    /// <summary>A topic to change: saving it with <see cref="SaveAsync"/> stores the changes.</summary>
    Task<ExamTopic?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The topics with the given ids that exist, to assign to a document, ordered by name like the list.</summary>
    Task<IReadOnlyList<ExamTopic>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Stores the changes to topics found with <see cref="FindAsync"/>.</summary>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Deletes the topic and its links to documents; the documents stay.</summary>
    /// <returns>Whether there was such a topic.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
