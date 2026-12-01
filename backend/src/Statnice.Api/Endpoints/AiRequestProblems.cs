using Microsoft.AspNetCore.Http.HttpResults;
using Statnice.Api.Endpoints.Chat;

namespace Statnice.Api.Endpoints;

/// <summary>
/// The problem responses that the endpoints calling the AI provider (the chat and the quiz) share, so a rejection
/// they have in common reads the same from each. A failed CAPTCHA is <see cref="Captcha.CaptchaProblems.Failed"/>.
/// </summary>
internal static class AiRequestProblems
{
    /// <summary>A problem with a machine-readable <c>code</c>, which the frontend maps to a Czech message.</summary>
    public static ProblemHttpResult Problem(string code, string title, int statusCode = StatusCodes.Status400BadRequest) =>
        TypedResults.Problem(
            statusCode: statusCode,
            title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    public static ProblemHttpResult UnknownTopic() => Problem(QuestionRejectionCodes.UnknownTopic, "There is no such topic.");

    public static ProblemHttpResult DailyCapReached() =>
        Problem(
            QuestionRejectionCodes.DailyCapReached,
            "Today's AI cost has reached the daily cap. Questions and the quiz are available again after midnight (Europe/Prague).",
            StatusCodes.Status429TooManyRequests);
}
