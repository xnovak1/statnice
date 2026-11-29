using Statnice.Domain.Topics;

namespace Statnice.Application.Topics;

/// <summary>Use case: anyone lists the exam topics, ordered by name (F6).</summary>
public sealed class ListTopicsHandler(IExamTopicRepository topics)
{
    public Task<IReadOnlyList<ExamTopic>> HandleAsync(CancellationToken cancellationToken) =>
        topics.ListAsync(cancellationToken);
}
