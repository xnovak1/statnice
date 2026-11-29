using Statnice.Domain.Topics;

namespace Statnice.Application.Topics;

/// <summary>Finds the topics the admin chose for a document.</summary>
internal static class TopicAssignment
{
    /// <returns>The topics, or <c>null</c> when one of them does not exist.</returns>
    public static async Task<IReadOnlyList<ExamTopic>?> FindAllAsync(
        IExamTopicRepository topics, IReadOnlyCollection<Guid> topicIds, CancellationToken cancellationToken)
    {
        var distinct = topicIds.Distinct().ToList();
        var found = await topics.FindManyAsync(distinct, cancellationToken);
        return found.Count == distinct.Count ? found : null;
    }
}
