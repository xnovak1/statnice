namespace Statnice.Application.Topics;

/// <summary>Use case: the admin renames an exam topic (F6).</summary>
public sealed class RenameTopicHandler(IExamTopicRepository topics)
{
    public async Task<TopicResult> HandleAsync(Guid id, string? name, CancellationToken cancellationToken)
    {
        var topic = await topics.FindAsync(id, cancellationToken);
        if (topic is null)
        {
            return new TopicResult.NotFound();
        }

        if (await TopicNames.CheckAsync(topics, name, exceptId: id, cancellationToken) is { } rejection)
        {
            return new TopicResult.Rejected(rejection);
        }

        topic.Rename(name!);
        await topics.SaveAsync(cancellationToken);
        return new TopicResult.Saved(topic);
    }
}
