using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Application.Captcha;
using Statnice.Application.Topics;
using Statnice.Application.Usage;
using Statnice.Domain.Usage;

namespace Statnice.Application.Chat;

/// <summary>
/// Use case: anyone asks a question (F1, F4, F5), optionally limited to one exam topic, possibly following
/// up on the earlier turns of the conversation, which the browser sends along (F8). The question, with the
/// latest earlier questions so that "and what about X?" finds X in context, is embedded; the closest
/// passages (of that topic's documents, or of all) are retrieved and numbered in the prompt with the earlier
/// turns, and the model's answer streams back through the <see cref="CitationFilter"/>, followed by the
/// citations. Neither the questions nor the answers are stored or logged. Each AI call is recorded with its cost,
/// and once the day's AI cost reaches the daily cap, questions are refused before any AI call (F9). A visitor's
/// question must carry a solved CAPTCHA challenge (L2), checked before the daily cap.
/// </summary>
public sealed partial class AskQuestionHandler(
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IPassageSearch passageSearch,
    IExamTopicRepository topics,
    IChatClient chatClient,
    HumanVerification humanVerification,
    DailyCostCap costCap,
    IOptions<RetrievalOptions> retrievalOptions,
    ILogger<AskQuestionHandler> logger)
{
    /// <summary>The longest question accepted, in characters.</summary>
    public const int MaxQuestionLength = 2000;

    /// <summary>The most earlier turns a question may follow up on; the browser sends only the latest ones.</summary>
    public const int MaxHistoryTurns = 10;

    /// <summary>The longest earlier answer accepted, in characters.</summary>
    public const int MaxAnswerLength = 20000;

    /// <summary>How many of the latest earlier questions are embedded with the question to retrieve passages.</summary>
    public const int RetrievalHistoryQuestions = 2;

    /// <summary>Why a question is not answered at all, or <c>null</c> when it can be asked.</summary>
    public static QuestionRejection? Check(string? question, IReadOnlyList<ConversationTurn?>? history = null) =>
        string.IsNullOrWhiteSpace(question) ? QuestionRejection.Empty
        : question.Length > MaxQuestionLength ? QuestionRejection.TooLong
        : history is not null && !IsValid(history) ? QuestionRejection.InvalidHistory
        : null;

    /// <summary>
    /// Why a question is not answered at all, also checking that the topic to limit it to exists, that a visitor
    /// solved a CAPTCHA challenge (which is then used up) and that the daily cost cap has not been reached.
    /// </summary>
    public async Task<QuestionRejection?> CheckAsync(AskedQuestion asked, CancellationToken cancellationToken)
    {
        if (Check(asked.Text, asked.History) is { } rejection)
        {
            return rejection;
        }

        if (asked.TopicId is { } id && !await topics.ExistsAsync(id, cancellationToken))
        {
            return QuestionRejection.UnknownTopic;
        }

        if (!await humanVerification.PassesAsync(asked.Requester, cancellationToken))
        {
            return QuestionRejection.CaptchaFailed;
        }

        var spending = await costCap.CheckAsync(cancellationToken);
        if (spending.IsReached)
        {
            costCap.LogRefused(spending);
            return QuestionRejection.DailyCapReached;
        }

        return null;
    }

    private static bool IsValid(IReadOnlyList<ConversationTurn?> history) =>
        history.Count <= MaxHistoryTurns
        && history.All(turn => turn is { Question: { } q, Answer: { } a }
            && !string.IsNullOrWhiteSpace(q) && q.Length <= MaxQuestionLength && a.Length <= MaxAnswerLength);

    /// <summary>
    /// Answers a question that passed <see cref="CheckAsync"/>, in the context of its earlier turns, from the
    /// documents of its topic, or of every topic and none when it has no topic.
    /// </summary>
    public async IAsyncEnumerable<AnswerEvent> HandleAsync(
        AskedQuestion asked, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (Check(asked.Text, asked.History) is { } rejection)
        {
            throw new ArgumentException($"The question was rejected: {rejection}.", nameof(asked));
        }

        var question = asked.Text!;
        IReadOnlyList<ConversationTurn> history = [.. asked.History.OfType<ConversationTurn>()];
        var topicId = asked.TopicId;

        // A try block with a catch clause cannot yield, so each provider call is wrapped on its own.
        var retrieved = await TryAsync(() => RetrieveAsync(question, history, topicId, cancellationToken), cancellationToken);
        if (!retrieved.Succeeded)
        {
            yield return new AnswerEvent.Failed(AnswerFailure.ProviderError);
            yield break;
        }

        var passages = retrieved.Value!;
        var filter = new CitationFilter(passages);
        decimal? answerCost = null;
        var updates = chatClient
            .GetStreamingResponseAsync(PromptBuilder.Build(question, history, passages), cancellationToken: cancellationToken)
            .GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                var next = await TryAsync(async () => await updates.MoveNextAsync() ? updates.Current : null, cancellationToken);
                if (!next.Succeeded)
                {
                    yield return new AnswerEvent.Failed(AnswerFailure.ProviderError);
                    yield break;
                }

                if (next.Value is null)
                {
                    break;
                }

                answerCost = ProviderCost.Read(next.Value.AdditionalProperties) ?? answerCost;

                if (filter.Push(next.Value.Text) is { Length: > 0 } text)
                {
                    yield return new AnswerEvent.Delta(text);
                }
            }
        }
        finally
        {
            await updates.DisposeAsync();

            // Recorded however the answer ended (finished, failed, or the asker left), and not cancelled with the
            // request: the provider charges for what it generated. OpenRouter reports the cost only in the final
            // chunk, so an answer cut off before it is recorded as costing nothing (ADR-0001).
            await costCap.RecordAsync(AiCallKind.Chat, answerCost, CancellationToken.None);
        }

        if (filter.Flush() is { Length: > 0 } rest)
        {
            yield return new AnswerEvent.Delta(rest);
        }

        LogAnswered(passages.Count, filter.Citations.Count);
        yield return new AnswerEvent.Cited(filter.Citations);
        yield return new AnswerEvent.Done();
    }

    private async Task<IReadOnlyList<RetrievedPassage>> RetrieveAsync(
        string question, IReadOnlyList<ConversationTurn> history, Guid? topicId, CancellationToken cancellationToken)
    {
        // Only the questions: the earlier answers are long and would pull the search away from what is asked now.
        var query = string.Join('\n', history.TakeLast(RetrievalHistoryQuestions).Select(t => t.Question).Append(question));
        var embeddings = await embeddingGenerator.GenerateAsync([query], cancellationToken: cancellationToken);
        await costCap.RecordAsync(AiCallKind.QuestionEmbedding, ProviderCost.Read(embeddings.AdditionalProperties), CancellationToken.None);
        var embedding = embeddings.Single();
        return await passageSearch.FindSimilarAsync(embedding.Vector, retrievalOptions.Value.TopK, topicId, cancellationToken);
    }

    /// <summary>
    /// Runs a provider call; a failure is logged, without any question or answer text. Only the asker
    /// leaving cancels: a provider timeout also surfaces as a cancellation, but it is a failure.
    /// </summary>
    private async Task<Attempt<T>> TryAsync<T>(Func<Task<T>> call, CancellationToken cancellationToken)
    {
        try
        {
            return new Attempt<T>(true, await call());
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the exception's type: provider messages may echo the prompt back.
            LogProviderFailed(exception.GetType().FullName);
            return new Attempt<T>(false, default);
        }
    }

    private readonly record struct Attempt<T>(bool Succeeded, T? Value);

    [LoggerMessage(LogLevel.Information, "Answered a question from {PassageCount} passages with {CitationCount} citations")]
    private partial void LogAnswered(int passageCount, int citationCount);

    [LoggerMessage(LogLevel.Error, "The AI provider failed while answering a question ({ExceptionType})")]
    private partial void LogProviderFailed(string? exceptionType);
}

public enum QuestionRejection
{
    /// <summary>The question is empty or only whitespace.</summary>
    Empty,

    /// <summary>Longer than <see cref="AskQuestionHandler.MaxQuestionLength"/> characters.</summary>
    TooLong,

    /// <summary>The topic to limit the question to does not exist.</summary>
    UnknownTopic,

    /// <summary>
    /// More than <see cref="AskQuestionHandler.MaxHistoryTurns"/> earlier turns, or one with an empty or too long
    /// question or a too long answer.
    /// </summary>
    InvalidHistory,

    /// <summary>A visitor sent no CAPTCHA solution, or one that is invalid, expired or used before (L2).</summary>
    CaptchaFailed,

    /// <summary>Today's AI calls have cost the daily cap or more (F9); questions are answered again after midnight.</summary>
    DailyCapReached,
}
