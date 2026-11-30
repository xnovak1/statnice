using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http.HttpResults;
using Statnice.Api.Endpoints.Captcha;
using Statnice.Api.RateLimiting;
using Statnice.Application.Chat;

namespace Statnice.Api.Endpoints.Chat;

/// <summary>The chat (F1, F4, F5): anyone asks a question and the answer streams back over SSE.</summary>
internal static class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChat(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/chat", Ask)
            .WithTags("Chat")
            .WithName("AskQuestion")
            .Produces<AnswerStreamEvents>(StatusCodes.Status200OK, contentType: "text/event-stream")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithSummary("Answers a question from the documents as Server-Sent Events.")
            .WithDescription(
                "Streams `delta` events with the answer's Markdown, then `citations` for the [n] markers left in " +
                "it, then `done`. On failure it sends `error` instead, e.g. code `providerError`, and nothing " +
                "follows. With `topicId`, only the documents of that exam topic are searched; an unknown topic is " +
                "rejected with code `unknownTopic`. `history` carries the earlier turns of the conversation (at most " +
                $"{AskQuestionHandler.MaxHistoryTurns}), so a follow-up is answered and searched in their context; an invalid " +
                "history is rejected with code `invalidHistory`. " +
                "Everyone but the logged-in admin sends `captcha`, the solution of a challenge from `GET /api/captcha/challenge`; " +
                "a missing, invalid, expired or already used one is rejected with 403 and code `captchaFailed` (after the " +
                "checks above, before the limits below, so it uses up neither). " +
                "Each client address may ask a limited number of questions per window (the logged-in admin is not " +
                "limited); over it the question is rejected with 429, code `rateLimited`, `retryAt` (when to ask again) " +
                "and `Retry-After`. Once the day's AI cost (from midnight Europe/Prague) reaches the daily cap, every question, the " +
                "admin's too, is rejected with 429 and code `dailyCapReached` until midnight. The response schema lists the data of " +
                "each event type by its name.");

        return routes;
    }

    private static async Task<Results<ServerSentEventsResult<object>, ProblemHttpResult>> Ask(
        AskQuestionRequest request, AskQuestionHandler handler, QuestionRateLimiter rateLimiter, HttpContext context)
    {
        var asked = new AskedQuestion(
            context.Requester(request.Captcha), request.Question, request.History.ToTurns(), request.TopicId);
        switch (await handler.CheckAsync(asked, context.RequestAborted))
        {
            case QuestionRejection.Empty:
                return Rejected(QuestionRejectionCodes.EmptyQuestion, "Type a question.");
            case QuestionRejection.TooLong:
                return Rejected(
                    QuestionRejectionCodes.QuestionTooLong,
                    $"The question is longer than {AskQuestionHandler.MaxQuestionLength} characters.");
            case QuestionRejection.UnknownTopic:
                return Rejected(QuestionRejectionCodes.UnknownTopic, "There is no such topic.");
            case QuestionRejection.InvalidHistory:
                return Rejected(
                    QuestionRejectionCodes.InvalidHistory,
                    $"The conversation has more than {AskQuestionHandler.MaxHistoryTurns} earlier turns, or one that is empty or too long.");
            case QuestionRejection.CaptchaFailed:
                return CaptchaProblems.Failed();
            case QuestionRejection.DailyCapReached:
                return Rejected(
                    QuestionRejectionCodes.DailyCapReached,
                    "Today's AI cost has reached the daily cap. Questions are answered again after midnight (Europe/Prague).",
                    StatusCodes.Status429TooManyRequests);
        }

        // Last, so that only questions that are going to be answered use up the address's limit.
        if (rateLimiter.TryAcquire(context) is { } rateLimited)
        {
            return rateLimited;
        }

        // Tells nginx not to buffer the stream (ADR-0005), so each piece reaches the browser at once.
        context.Response.Headers["X-Accel-Buffering"] = "no";
        return TypedResults.ServerSentEvents(
            StreamAsync(
                handler.HandleAsync(asked, context.RequestAborted),
                context.RequestAborted));
    }

    private static async IAsyncEnumerable<SseItem<object>> StreamAsync(
        IAsyncEnumerable<AnswerEvent> events, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var answerEvent in events.WithCancellation(cancellationToken))
        {
            yield return answerEvent switch
            {
                AnswerEvent.Delta(var text) => new SseItem<object>(new AnswerDeltaEvent(text), AnswerEventTypes.Delta),
                AnswerEvent.Cited(var citations) => new SseItem<object>(
                    new AnswerCitationsEvent([.. citations.Select(c => c.ToResponse())]), AnswerEventTypes.Citations),
                AnswerEvent.Done => new SseItem<object>(new AnswerDoneEvent(), AnswerEventTypes.Done),
                AnswerEvent.Failed(AnswerFailure.ProviderError) => new SseItem<object>(
                    new AnswerErrorEvent(AnswerErrorCodes.ProviderError), AnswerEventTypes.Error),
                _ => throw new InvalidOperationException($"Unexpected answer event {answerEvent}."),
            };
        }
    }

    private static ProblemHttpResult Rejected(string code, string title, int statusCode = StatusCodes.Status400BadRequest) =>
        TypedResults.Problem(
            statusCode: statusCode,
            title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
