using Statnice.Api.Endpoints.Captcha;
using Statnice.Api.Endpoints.Documents;
using Statnice.Application.Chat;

namespace Statnice.Api.Endpoints.Chat;

/// <summary>
/// A question to answer from the documents, in Czech or English: only from those of the exam topic
/// <c>topicId</c>, or from every document when it is left out. <c>history</c> holds the earlier turns of the
/// conversation, oldest first (at most 10), so a follow-up question is answered in their context; the server
/// stores no conversation. <c>captcha</c> is the solution of a challenge from <c>GET /api/captcha/challenge</c>,
/// required from everyone but the logged-in admin.
/// </summary>
public sealed record AskQuestionRequest(
    string? Question,
    Guid? TopicId = null,
    IReadOnlyList<ConversationTurnRequest?>? History = null,
    string? Captcha = null);

/// <summary>An earlier question of the conversation and the answer it got, as the browser shows it.</summary>
public sealed record ConversationTurnRequest(string? Question, string? Answer);

/// <summary>SSE event <c>delta</c>: the next piece of the answer's Markdown.</summary>
public sealed record AnswerDeltaEvent(string Text);

/// <summary>SSE event <c>citations</c>: what each <c>[n]</c> left in the answer points to, once it is complete.</summary>
public sealed record AnswerCitationsEvent(IReadOnlyList<CitationResponse> Citations);

/// <summary>
/// The passage behind <c>[Number]</c>: its document and the format the viewer shows it in, and where it is,
/// so the viewer can open it there and highlight it (F4). For a PDF, the page it starts on and the boxes of its
/// lines (PDF points from the page's top-left corner); for HTML, the section <see cref="Heading"/> and the
/// <see cref="Anchors"/> of the cited elements (their <c>data-anchor</c>), with no page or regions.
/// </summary>
public sealed record CitationResponse(
    int Number,
    Guid DocumentId,
    string DocumentName,
    DocumentFormatResponse DocumentFormat,
    int? Page,
    string? Heading,
    IReadOnlyList<RegionResponse> Regions,
    IReadOnlyList<string> Anchors);

/// <summary>SSE event <c>done</c>: the answer is complete.</summary>
public sealed record AnswerDoneEvent;

/// <summary>SSE event <c>error</c>: the answer failed; <see cref="Code"/> is one of <see cref="AnswerErrorCodes"/>.</summary>
public sealed record AnswerErrorEvent(string Code);

/// <summary>
/// Describes the answer stream in the OpenAPI document, so the frontend's types are generated: each
/// property is the data of the SSE event of that name. It is never sent as a whole.
/// </summary>
public sealed record AnswerStreamEvents(
    AnswerDeltaEvent Delta, AnswerCitationsEvent Citations, AnswerDoneEvent Done, AnswerErrorEvent Error);

/// <summary>The event types of the answer stream, in the order they arrive.</summary>
public static class AnswerEventTypes
{
    public const string Delta = "delta";
    public const string Citations = "citations";
    public const string Done = "done";
    public const string Error = "error";
}

/// <summary>Machine-readable codes of a failed answer; the frontend shows a Czech message for each.</summary>
public static class AnswerErrorCodes
{
    public const string ProviderError = "providerError";
}

/// <summary>The machine-readable <c>code</c> of a rejected question's problem response.</summary>
public static class QuestionRejectionCodes
{
    public const string EmptyQuestion = "emptyQuestion";
    public const string QuestionTooLong = "questionTooLong";
    public const string UnknownTopic = "unknownTopic";
    public const string InvalidHistory = "invalidHistory";

    /// <summary>A visitor sent no CAPTCHA solution, or an invalid, expired or used one (403).</summary>
    public const string CaptchaFailed = CaptchaProblems.CaptchaFailed;

    /// <summary>The client address asked too many questions in the current window (429, with <c>retryAt</c>).</summary>
    public const string RateLimited = "rateLimited";

    /// <summary>Today's AI cost has reached the daily cap (429); questions are answered again after midnight Europe/Prague.</summary>
    public const string DailyCapReached = "dailyCapReached";
}

internal static class ChatContractMapping
{
    /// <summary>The earlier turns as the use case checks them: a missing field stays missing, so it is rejected.</summary>
    public static IReadOnlyList<ConversationTurn?> ToTurns(this IReadOnlyList<ConversationTurnRequest?>? history) =>
        history is null ? [] : [.. history.Select(t => t is null ? null : new ConversationTurn(t.Question!, t.Answer!))];

    public static CitationResponse ToResponse(this Citation citation) =>
        new(
            citation.Number,
            citation.DocumentId,
            citation.DocumentName,
            citation.DocumentFormat.ToResponse(),
            citation.Location.Page,
            citation.Location.Heading,
            [.. citation.Location.Regions.Select(r => r.ToResponse())],
            citation.Location.Anchors);
}
