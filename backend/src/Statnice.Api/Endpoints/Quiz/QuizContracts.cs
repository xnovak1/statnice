using Statnice.Api.Endpoints.Captcha;
using Statnice.Api.Endpoints.Chat;

namespace Statnice.Api.Endpoints.Quiz;

/// <summary>
/// A request for a new quiz question: <c>topicId</c> limits it to that exam topic's documents (omit it for all
/// documents, those with no topic included); <c>excludeChunkIds</c> lists the chunk ids already used in this quiz (at
/// most 50), avoided while other chunks exist. <c>captcha</c> is the solution of a challenge from
/// <c>GET /api/captcha/challenge</c>, required from everyone but the logged-in admin.
/// </summary>
public sealed record GenerateQuizQuestionRequest(
    Guid? TopicId = null, IReadOnlyList<Guid>? ExcludeChunkIds = null, string? Captcha = null);

/// <summary>
/// A quiz question in Czech, with the ids of the chunks it was generated from. Send both back with the answer:
/// the server stores no quiz.
/// </summary>
public sealed record QuizQuestionResponse(string Question, IReadOnlyList<Guid> ChunkIds);

/// <summary>
/// The visitor's answer to a quiz question: the <c>question</c> and <c>chunkIds</c> exactly as
/// <c>POST /api/quiz/questions</c> returned them, and the <c>answer</c>, in Czech or English. <c>captcha</c> is the
/// solution of a new challenge, as for a question.
/// </summary>
public sealed record EvaluateQuizAnswerRequest(
    string? Question, IReadOnlyList<Guid>? ChunkIds, string? Answer, string? Captcha = null);

/// <summary>
/// How the answer did: the <see cref="Verdict"/>, the <see cref="Feedback"/> in Markdown (in the language of the
/// answer) with <c>[n]</c> markers, and what each marker points to, like the chat's <c>citations</c> event.
/// </summary>
public sealed record QuizEvaluationResponse(
    QuizVerdictResponse Verdict, string Feedback, IReadOnlyList<CitationResponse> Citations);

public enum QuizVerdictResponse
{
    Correct,
    Partial,
    Incorrect,
}

/// <summary>The machine-readable <c>code</c> of a rejected quiz request's problem response.</summary>
public static class QuizRejectionCodes
{
    public const string EmptyAnswer = "emptyAnswer";
    public const string AnswerTooLong = "answerTooLong";
    public const string InvalidQuiz = "invalidQuiz";

    /// <summary>No ready document to generate a question from (409).</summary>
    public const string NoPassages = "noPassages";

    /// <summary>A passage of the quiz question no longer exists (409); ask for a new question.</summary>
    public const string QuizSourcesGone = "quizSourcesGone";

    /// <summary>A visitor sent no CAPTCHA solution, or an invalid, expired or used one (403).</summary>
    public const string CaptchaFailed = CaptchaProblems.CaptchaFailed;

    /// <summary>The AI provider failed or answered with something unusable (502).</summary>
    public const string ProviderError = AnswerErrorCodes.ProviderError;
}
