using Statnice.Domain.Topics;

namespace Statnice.Application.Topics;

/// <summary>Use case: the admin creates an exam topic (F6).</summary>
public sealed class CreateTopicHandler(IExamTopicRepository topics)
{
    public async Task<TopicResult> HandleAsync(string? name, CancellationToken cancellationToken)
    {
        if (await TopicNames.CheckAsync(topics, name, exceptId: null, cancellationToken) is { } rejection)
        {
            return new TopicResult.Rejected(rejection);
        }

        var topic = ExamTopic.Create(name!);
        await topics.AddAsync(topic, cancellationToken);
        return new TopicResult.Saved(topic);
    }
}

public abstract record TopicResult
{
    private TopicResult()
    {
    }

    public sealed record Saved(ExamTopic Topic) : TopicResult;

    public sealed record Rejected(TopicNameRejection Reason) : TopicResult;

    /// <summary>There is no topic with the given id.</summary>
    public sealed record NotFound : TopicResult;
}
