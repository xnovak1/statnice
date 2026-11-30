using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Application.Captcha;
using Statnice.Application.Chat;
using Statnice.Application.Topics;
using Statnice.Application.Usage;
using Statnice.Domain.Usage;

namespace Statnice.Application.Quiz;

/// <summary>
/// Use case: anyone asks for a quiz question (L1), optionally limited to one exam topic. A random chunk of a ready
/// document (of that topic, or of all, those with no topic included) is picked, avoiding the chunks the browser has
/// already used in this quiz while others exist, with up to
/// <see cref="QuizOptions.PassagesPerQuestion"/> consecutive chunks around it, and the chat model writes one
/// open question in Czech about them. The question goes back with the ids of its chunks, so that the answer can
/// be evaluated against the same passages; nothing is stored. Each call is recorded with its cost, and once the
/// day's AI cost reaches the daily cap, questions are refused before any AI call (F9). A visitor's request must
/// carry a solved CAPTCHA challenge (L2), checked before the daily cap.
/// </summary>
public sealed partial class GenerateQuizQuestionHandler(
    IQuizPassages quizPassages,
    IExamTopicRepository topics,
    IChatClient chatClient,
    HumanVerification humanVerification,
    DailyCostCap costCap,
    IOptions<QuizOptions> options,
    Random random,
    ILogger<GenerateQuizQuestionHandler> logger)
{
    /// <summary>The most chunk ids a request may ask to avoid; the browser sends the latest ones of the quiz.</summary>
    public const int MaxExcludedChunks = 50;

    /// <summary>
    /// Picks the passages of a new question, or says why none can be generated, before any AI call; a visitor's
    /// CAPTCHA solution is used up only when everything before it passed.
    /// </summary>
    public async Task<QuizPreparation> PrepareAsync(
        Requester requester, QuizQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var avoid = request.ExcludeChunkIds ?? [];
        if (avoid.Count > MaxExcludedChunks)
        {
            return QuizPreparation.Rejected(QuizRejection.InvalidQuiz);
        }

        if (request.TopicId is { } topicId && !await topics.ExistsAsync(topicId, cancellationToken))
        {
            return QuizPreparation.Rejected(QuizRejection.UnknownTopic);
        }

        var passages = await PickPassagesAsync(request.TopicId, avoid, cancellationToken);
        if (passages.Count == 0)
        {
            return QuizPreparation.Rejected(QuizRejection.NoPassages);
        }

        if (!await humanVerification.PassesAsync(requester, cancellationToken))
        {
            return QuizPreparation.Rejected(QuizRejection.CaptchaFailed);
        }

        var spending = await costCap.CheckAsync(cancellationToken);
        if (spending.IsReached)
        {
            costCap.LogRefused(spending);
            return QuizPreparation.Rejected(QuizRejection.DailyCapReached);
        }

        return QuizPreparation.Ready(passages);
    }

    /// <summary>
    /// Asks the model for a question about the passages that <see cref="PrepareAsync"/> picked; <c>null</c> when the
    /// provider failed or wrote no question.
    /// </summary>
    public async Task<QuizQuestion?> GenerateAsync(IReadOnlyList<RetrievedPassage> passages, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfZero(passages.Count);

        decimal? cost = null;
        string text;
        try
        {
            var response = await chatClient.GetResponseAsync(PromptBuilder.BuildQuizQuestion(passages), cancellationToken: cancellationToken);
            cost = ProviderCost.Read(response.AdditionalProperties);
            text = response.Text.Trim();
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the exception's type: provider messages may echo the prompt back.
            LogProviderFailed(exception.GetType().FullName);
            return null;
        }
        finally
        {
            await costCap.RecordAsync(AiCallKind.QuizQuestion, cost, CancellationToken.None);
        }

        if (text.Length == 0)
        {
            LogNoQuestion();
            return null;
        }

        LogGenerated(passages.Count);
        return new QuizQuestion(text, [.. passages.Select(p => p.Chunk.Id)]);
    }

    private async Task<IReadOnlyList<RetrievedPassage>> PickPassagesAsync(
        Guid? topicId, IReadOnlyCollection<Guid> avoid, CancellationToken cancellationToken)
    {
        if (await quizPassages.PickRandomAsync(topicId, avoid, cancellationToken) is not { } anchor)
        {
            return [];
        }

        var window = QuizPassageWindow.Around(anchor, options.Value.PassagesPerQuestion, random);
        return await quizPassages.InWindowAsync(window, cancellationToken);
    }

    [LoggerMessage(LogLevel.Information, "Generated a quiz question from {PassageCount} passages")]
    private partial void LogGenerated(int passageCount);

    [LoggerMessage(LogLevel.Error, "The AI provider failed while generating a quiz question ({ExceptionType})")]
    private partial void LogProviderFailed(string? exceptionType);

    [LoggerMessage(LogLevel.Error, "The AI provider returned no quiz question")]
    private partial void LogNoQuestion();
}

/// <summary>
/// A request for a quiz question: the exam topic to limit it to (<c>null</c> for all documents) and the chunks already
/// used in this quiz, to avoid while others exist.
/// </summary>
public sealed record QuizQuestionRequest(Guid? TopicId, IReadOnlyCollection<Guid>? ExcludeChunkIds);

/// <summary>A generated quiz question and the ids of the chunks it was generated from, in the order they were numbered.</summary>
public sealed record QuizQuestion(string Text, IReadOnlyList<Guid> ChunkIds);
