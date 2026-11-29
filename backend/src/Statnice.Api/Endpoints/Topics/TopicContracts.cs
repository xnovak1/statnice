using Statnice.Domain.Topics;

namespace Statnice.Api.Endpoints.Topics;

/// <summary>An exam topic (F6).</summary>
public sealed record TopicResponse(Guid Id, string Name);

/// <summary>The name of a topic to create, or a topic's new name.</summary>
public sealed record TopicNameRequest(string? Name);

/// <summary>The machine-readable <c>code</c> of a rejected topic name's problem response.</summary>
public static class TopicRejectionCodes
{
    public const string EmptyName = "emptyName";
    public const string NameTooLong = "nameTooLong";
    public const string DuplicateName = "duplicateName";
}

internal static class TopicContractMapping
{
    public static TopicResponse ToResponse(this ExamTopic topic) => new(topic.Id, topic.Name);
}
