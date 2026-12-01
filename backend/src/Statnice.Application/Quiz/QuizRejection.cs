using Statnice.Application.Chat;
using Statnice.Application.Usage;

namespace Statnice.Application.Quiz;

/// <summary>Why a quiz request is not handled at all (L1).</summary>
public enum QuizRejection
{
    /// <summary>The answer is empty or only whitespace.</summary>
    EmptyAnswer,

    /// <summary>The answer is longer than <see cref="EvaluateQuizAnswerHandler.MaxAnswerLength"/> characters.</summary>
    AnswerTooLong,

    /// <summary>
    /// The quiz question sent back is empty or too long, or its chunk ids are missing, repeated or more than
    /// <see cref="QuizOptions.PassagesPerQuestion"/>, or a request for a question excludes more than
    /// <see cref="GenerateQuizQuestionHandler.MaxExcludedChunks"/> chunks; the browser never sends such a quiz.
    /// </summary>
    InvalidQuiz,

    /// <summary>The exam topic to limit the quiz to does not exist.</summary>
    UnknownTopic,

    /// <summary>There is no ready document to generate a question from.</summary>
    NoPassages,

    /// <summary>A passage of the quiz question no longer exists, e.g. its document was deleted meanwhile.</summary>
    SourcesGone,

    /// <summary>A visitor sent no CAPTCHA solution, or one that is invalid, expired or used before (L2).</summary>
    CaptchaFailed,

    /// <summary>Today's AI calls have cost the daily cap or more (F9).</summary>
    DailyCapReached,
}

/// <summary>
/// The outcome of checking a quiz request before any AI call: either why it is rejected, or the passages to
/// put in the prompt.
/// </summary>
public sealed record QuizPreparation
{
    private QuizPreparation(QuizRejection? rejection, IReadOnlyList<RetrievedPassage> passages)
    {
        Rejection = rejection;
        Passages = passages;
    }

    /// <summary>Why the request is rejected, or <c>null</c> when it can go to the model with <see cref="Passages"/>.</summary>
    public QuizRejection? Rejection { get; }

    /// <summary>The passages of the quiz question, in the order they are numbered; empty when rejected.</summary>
    public IReadOnlyList<RetrievedPassage> Passages { get; }

    public static QuizPreparation Rejected(QuizRejection rejection) => new(rejection, []);

    public static QuizPreparation Ready(IReadOnlyList<RetrievedPassage> passages) => new(null, passages);

    /// <summary>Ready with the passages, unless <see cref="AiRequestGuard"/> refused the request.</summary>
    public static QuizPreparation Guarded(AiRequestRefusal? refusal, IReadOnlyList<RetrievedPassage> passages) => refusal switch
    {
        AiRequestRefusal.CaptchaFailed => Rejected(QuizRejection.CaptchaFailed),
        AiRequestRefusal.DailyCapReached => Rejected(QuizRejection.DailyCapReached),
        _ => Ready(passages),
    };
}
