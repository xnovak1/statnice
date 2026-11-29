using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Application.Topics;

namespace Statnice.Application.Chat;

/// <summary>
/// Use case: anyone asks a question (F1, F4, F5), optionally limited to one exam topic. The question is
/// embedded, the closest passages (of that topic's documents, or of all) are retrieved and numbered in the prompt, and the model's answer streams back through the
/// <see cref="CitationFilter"/>, followed by the citations. Neither the question nor the answer is stored
/// or logged.
/// </summary>
public sealed partial class AskQuestionHandler(
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IPassageSearch passageSearch,
    IExamTopicRepository topics,
    IChatClient chatClient,
    IOptions<RetrievalOptions> retrievalOptions,
    ILogger<AskQuestionHandler> logger)
{
    /// <summary>The longest question accepted, in characters.</summary>
    public const int MaxQuestionLength = 2000;

    /// <summary>Why a question is not answered at all, or <c>null</c> when it can be asked.</summary>
    public static QuestionRejection? Check(string? question) =>
        string.IsNullOrWhiteSpace(question) ? QuestionRejection.Empty
        : question.Length > MaxQuestionLength ? QuestionRejection.TooLong
        : null;

    /// <summary>Why a question is not answered at all, also checking that the topic to limit it to exists.</summary>
    public async Task<QuestionRejection?> CheckAsync(string? question, Guid? topicId, CancellationToken cancellationToken) =>
        Check(question) ?? (topicId is { } id && !await topics.ExistsAsync(id, cancellationToken)
            ? QuestionRejection.UnknownTopic
            : null);

    /// <summary>
    /// Answers a question that passed <see cref="CheckAsync"/>, from the documents of <paramref name="topicId"/>,
    /// or of every topic and none when it is <c>null</c>.
    /// </summary>
    public async IAsyncEnumerable<AnswerEvent> HandleAsync(
        string question, Guid? topicId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (Check(question) is { } rejection)
        {
            throw new ArgumentException($"The question was rejected: {rejection}.", nameof(question));
        }

        // A try block with a catch clause cannot yield, so each provider call is wrapped on its own.
        var retrieved = await TryAsync(() => RetrieveAsync(question, topicId, cancellationToken), cancellationToken);
        if (!retrieved.Succeeded)
        {
            yield return new AnswerEvent.Failed(AnswerFailure.ProviderError);
            yield break;
        }

        var passages = retrieved.Value!;
        var filter = new CitationFilter(passages);
        var updates = chatClient
            .GetStreamingResponseAsync(PromptBuilder.Build(question, passages), cancellationToken: cancellationToken)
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

                if (filter.Push(next.Value.Text) is { Length: > 0 } text)
                {
                    yield return new AnswerEvent.Delta(text);
                }
            }
        }
        finally
        {
            await updates.DisposeAsync();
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
        string question, Guid? topicId, CancellationToken cancellationToken)
    {
        var embedding = await embeddingGenerator.GenerateAsync(question, cancellationToken: cancellationToken);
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
}
