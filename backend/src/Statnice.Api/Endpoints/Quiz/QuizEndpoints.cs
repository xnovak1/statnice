using Microsoft.AspNetCore.Http.HttpResults;
using Statnice.Api.Endpoints.Captcha;
using Statnice.Api.Endpoints.Chat;
using Statnice.Api.RateLimiting;
using Statnice.Application.Quiz;

namespace Statnice.Api.Endpoints.Quiz;

/// <summary>
/// Quiz mode (L1): anyone gets a question generated from the documents and has their answer evaluated. Both calls
/// are plain JSON, and both are limited like questions to the chat: a visitor solves a CAPTCHA challenge (L2), and the
/// per-IP limit and the daily cost cap apply (F9).
/// </summary>
internal static class QuizEndpoints
{
    private const string LimitsDescription =
        "Everyone but the logged-in admin sends `captcha`, the solution of a challenge from `GET /api/captcha/challenge`; " +
        "a missing, invalid, expired or already used one is rejected with 403 and code `captchaFailed` (after the checks " +
        "above, before the limits below, so it uses up neither). " +
        "Each client address shares the chat's limit on questions per window (the logged-in admin is not limited); over " +
        "it the request is rejected with 429, code `rateLimited`, `retryAt` and `Retry-After`. Only requests that " +
        "passed every other check count. Once the day's AI cost reaches the daily cap, it is rejected with 429 and code " +
        "`dailyCapReached` until midnight (Europe/Prague). When the AI provider fails, the response is 502 with code " +
        "`providerError`.";

    public static IEndpointRouteBuilder MapQuiz(this IEndpointRouteBuilder routes)
    {
        var quiz = routes.MapGroup("/quiz").WithTags("Quiz");

        quiz.MapPost("/questions", GenerateQuestion)
            .WithName("GenerateQuizQuestion")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithSummary("Generates a quiz question from a few consecutive passages of a random ready document.")
            .WithDescription(
                "Returns the question (in Czech) and the ids of the chunks it was generated from; send both back with " +
                "the answer. With `topicId`, only the documents of that exam topic are used; an unknown topic is rejected " +
                "with code `unknownTopic`. `excludeChunkIds` (the chunks already used in this quiz, at most " +
                $"{GenerateQuizQuestionHandler.MaxExcludedChunks}; more is rejected with code `invalidQuiz`) are avoided " +
                "while other chunks exist. Without any ready document (in the topic) it is rejected with 409 and code " +
                "`noPassages`. " + LimitsDescription);

        quiz.MapPost("/evaluations", EvaluateAnswer)
            .WithName("EvaluateQuizAnswer")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithSummary("Evaluates the answer to a quiz question against the passages it was generated from.")
            .WithDescription(
                "Returns the verdict, Markdown feedback in the language of the answer with [n] markers, and the citations " +
                "they point to. An empty answer is rejected with code `emptyAnswer`, one longer than " +
                $"{EvaluateQuizAnswerHandler.MaxAnswerLength} characters with `answerTooLong`, and a question or chunk ids " +
                "that the question endpoint cannot have returned with `invalidQuiz` (all 400). When a passage no longer " +
                "exists (its document was deleted), it is rejected with 409 and code `quizSourcesGone`. " + LimitsDescription);

        return routes;
    }

    private static async Task<Results<Ok<QuizQuestionResponse>, ProblemHttpResult>> GenerateQuestion(
        GenerateQuizQuestionRequest request, GenerateQuizQuestionHandler handler, QuestionRateLimiter rateLimiter, HttpContext context)
    {
        var preparation = await handler.PrepareAsync(
            context.Requester(request.Captcha),
            new QuizQuestionRequest(request.TopicId, request.ExcludeChunkIds),
            context.RequestAborted);
        if (preparation.Rejection is { } rejection)
        {
            return Rejected(rejection);
        }

        // Last, so that only requests that are going to the model use up the address's limit.
        if (rateLimiter.TryAcquire(context) is { } rateLimited)
        {
            return rateLimited;
        }

        return await handler.GenerateAsync(preparation.Passages, context.RequestAborted) is { } question
            ? TypedResults.Ok(new QuizQuestionResponse(question.Text, question.ChunkIds))
            : ProviderError();
    }

    private static async Task<Results<Ok<QuizEvaluationResponse>, ProblemHttpResult>> EvaluateAnswer(
        EvaluateQuizAnswerRequest request, EvaluateQuizAnswerHandler handler, QuestionRateLimiter rateLimiter, HttpContext context)
    {
        var submitted = new SubmittedQuizAnswer(request.Question, request.ChunkIds, request.Answer);
        var preparation = await handler.PrepareAsync(context.Requester(request.Captcha), submitted, context.RequestAborted);
        if (preparation.Rejection is { } rejection)
        {
            return Rejected(rejection);
        }

        if (rateLimiter.TryAcquire(context) is { } rateLimited)
        {
            return rateLimited;
        }

        return await handler.EvaluateAsync(submitted, preparation.Passages, context.RequestAborted) is { } evaluation
            ? TypedResults.Ok(new QuizEvaluationResponse(
                evaluation.Verdict switch
                {
                    QuizVerdict.Correct => QuizVerdictResponse.Correct,
                    QuizVerdict.Partial => QuizVerdictResponse.Partial,
                    _ => QuizVerdictResponse.Incorrect,
                },
                evaluation.Feedback,
                [.. evaluation.Citations.Select(c => c.ToResponse())]))
            : ProviderError();
    }

    private static ProblemHttpResult Rejected(QuizRejection rejection) => rejection switch
    {
        QuizRejection.CaptchaFailed => CaptchaProblems.Failed(),
        QuizRejection.EmptyAnswer => Problem(QuizRejectionCodes.EmptyAnswer, "Type an answer."),
        QuizRejection.AnswerTooLong => Problem(
            QuizRejectionCodes.AnswerTooLong,
            $"The answer is longer than {EvaluateQuizAnswerHandler.MaxAnswerLength} characters."),
        QuizRejection.InvalidQuiz => Problem(
            QuizRejectionCodes.InvalidQuiz, "The quiz question or its chunk ids are not ones the quiz returned."),
        QuizRejection.UnknownTopic => Problem(QuestionRejectionCodes.UnknownTopic, "There is no such topic."),
        QuizRejection.NoPassages => Problem(
            QuizRejectionCodes.NoPassages, "There is no ready document to ask about.", StatusCodes.Status409Conflict),
        QuizRejection.SourcesGone => Problem(
            QuizRejectionCodes.QuizSourcesGone,
            "A passage of the question no longer exists; ask for a new question.",
            StatusCodes.Status409Conflict),
        QuizRejection.DailyCapReached => Problem(
            QuestionRejectionCodes.DailyCapReached,
            "Today's AI cost has reached the daily cap. The quiz is available again after midnight (Europe/Prague).",
            StatusCodes.Status429TooManyRequests),
        _ => throw new InvalidOperationException($"Unexpected quiz rejection {rejection}."),
    };

    private static ProblemHttpResult ProviderError() =>
        Problem(QuizRejectionCodes.ProviderError, "The AI provider failed; try again.", StatusCodes.Status502BadGateway);

    private static ProblemHttpResult Problem(string code, string title, int statusCode = StatusCodes.Status400BadRequest) =>
        TypedResults.Problem(
            statusCode: statusCode,
            title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
