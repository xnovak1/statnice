namespace Statnice.Domain.Usage;

/// <summary>What one call to the AI provider was for (F9).</summary>
public enum AiCallKind
{
    /// <summary>Answering a question.</summary>
    Chat,

    /// <summary>Embedding a question to retrieve passages for it.</summary>
    QuestionEmbedding,

    /// <summary>Embedding a document's chunks, at upload or re-indexing.</summary>
    DocumentEmbedding,

    /// <summary>Generating a quiz question (L1).</summary>
    QuizQuestion,

    /// <summary>Evaluating the answer to a quiz question (L1).</summary>
    QuizEvaluation,
}

/// <summary>
/// One AI call in the usage ledger (F9): what it was for, what the provider charged for it (in OpenRouter
/// credits, i.e. US dollars) and when. Deliberately no text: neither the question nor the answer is stored.
/// </summary>
public sealed record UsageEntry
{
    public UsageEntry(AiCallKind kind, decimal cost, DateTimeOffset recordedAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cost);
        Kind = kind;
        Cost = cost;
        RecordedAt = recordedAt;
    }

    public AiCallKind Kind { get; private init; }

    public decimal Cost { get; private init; }

    public DateTimeOffset RecordedAt { get; private init; }
}
