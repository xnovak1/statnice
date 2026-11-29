namespace Statnice.Application.Topics;

/// <summary>Use case: the admin deletes an exam topic; only its links to documents go with it (F6).</summary>
public sealed class DeleteTopicHandler(IExamTopicRepository topics)
{
    /// <returns>Whether there was such a topic.</returns>
    public Task<bool> HandleAsync(Guid id, CancellationToken cancellationToken) => topics.DeleteAsync(id, cancellationToken);
}
