using Statnice.Domain.Topics;

namespace Statnice.Application.Topics;

/// <summary>Why a topic name was not accepted.</summary>
public enum TopicNameRejection
{
    /// <summary>Empty or only white space.</summary>
    Empty,

    /// <summary>Longer than <see cref="ExamTopic.MaxNameLength"/>.</summary>
    TooLong,

    /// <summary>Another topic already has the name (ignoring case).</summary>
    Duplicate,
}

/// <summary>Checks a topic name the admin typed, for creating or renaming a topic.</summary>
internal static class TopicNames
{
    public static async Task<TopicNameRejection?> CheckAsync(
        IExamTopicRepository topics, string? name, Guid? exceptId, CancellationToken cancellationToken)
    {
        var normalized = ExamTopic.NormalizeName(name);
        if (normalized.Length == 0)
        {
            return TopicNameRejection.Empty;
        }

        if (normalized.Length > ExamTopic.MaxNameLength)
        {
            return TopicNameRejection.TooLong;
        }

        return await topics.NameTakenAsync(normalized, exceptId, cancellationToken) ? TopicNameRejection.Duplicate : null;
    }
}
