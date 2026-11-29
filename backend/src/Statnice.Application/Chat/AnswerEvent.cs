namespace Statnice.Application.Chat;

/// <summary>What happens while a question is answered, in the order it streams to the asker.</summary>
public abstract record AnswerEvent
{
    private AnswerEvent()
    {
    }

    /// <summary>The next piece of the answer's Markdown text.</summary>
    public sealed record Delta(string Text) : AnswerEvent;

    /// <summary>The passages the answer cited, once it is complete.</summary>
    public sealed record Cited(IReadOnlyList<Citation> Citations) : AnswerEvent;

    /// <summary>The answer is complete.</summary>
    public sealed record Done : AnswerEvent;

    /// <summary>The answer could not be completed; nothing follows.</summary>
    public sealed record Failed(AnswerFailure Reason) : AnswerEvent;
}

public enum AnswerFailure
{
    /// <summary>The AI provider could not embed the question or generate the answer.</summary>
    ProviderError,
}
