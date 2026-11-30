using Microsoft.AspNetCore.Http.HttpResults;
using Statnice.Application.Captcha;

namespace Statnice.Api.Endpoints.Captcha;

/// <summary>
/// A proof-of-work challenge (ALTCHA, L2): find <c>number</c> between 0 and <c>maxnumber</c> such that the hex
/// SHA-256 of <c>salt</c> followed by the number in decimal is <c>challenge</c>. <c>signature</c> is the server's
/// HMAC of the challenge; the salt carries the expiry.
/// </summary>
public sealed record ChallengeResponse(string Algorithm, string Challenge, int Maxnumber, string Salt, string Signature);

/// <summary>The CAPTCHA (L2): challenges for visitors to solve, and the problem response for a failed solution.</summary>
internal static class CaptchaEndpoints
{
    public static IEndpointRouteBuilder MapCaptcha(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/captcha/challenge", Issue)
            .WithTags("Captcha")
            .WithName("GetCaptchaChallenge")
            .WithSummary("Issues a proof-of-work challenge to solve before asking a question.")
            .WithDescription(
                "The solution is sent base64-encoded as the `captcha` field of a request that requires one: the JSON " +
                "`{ algorithm, challenge, number, salt, signature }`. A challenge can be used once, until it expires.");
        return routes;
    }

    private static Ok<ChallengeResponse> Issue(IssueChallengeHandler handler, HttpContext context)
    {
        // A fresh challenge every time: never cached by the browser or a proxy.
        context.Response.Headers.CacheControl = "no-store";
        var challenge = handler.Handle();
        return TypedResults.Ok(new ChallengeResponse(
            challenge.Algorithm, challenge.Hash, challenge.MaxNumber, challenge.Salt, challenge.Signature));
    }
}

/// <summary>What endpoints that require a human (L2) share.</summary>
internal static class CaptchaProblems
{
    /// <summary>The <c>code</c> of the 403 problem for a missing or invalid CAPTCHA solution.</summary>
    public const string CaptchaFailed = "captchaFailed";

    /// <summary>The requester of this request: the logged-in admin, or a visitor with the solution they sent.</summary>
    public static Requester Requester(this HttpContext context, string? captcha) =>
        // There is only one account, so any signed-in user is the admin (F7).
        context.User.Identity?.IsAuthenticated == true ? new Requester.Admin() : new Requester.Visitor(captcha);

    public static ProblemHttpResult Failed() =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "The CAPTCHA solution is missing, invalid, expired or already used. Solve a new challenge.",
            extensions: new Dictionary<string, object?> { ["code"] = CaptchaFailed });
}
