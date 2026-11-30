using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Statnice.Api.Tests;

/// <summary>
/// Fetches a challenge from <c>GET /api/captcha/challenge</c> and solves it by brute force, as the browser's
/// solver does, so tests can send a visitor's question with a valid <c>captcha</c> field. API tests run with a
/// low <c>Captcha:MaxNumber</c> (see <see cref="ApiFactory"/>), so solving takes no noticeable time.
/// </summary>
public static class CaptchaApi
{
    public static readonly Uri ChallengeUri = new("/api/captcha/challenge", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A challenge as the server issued it.</summary>
    public sealed record ChallengeBody(string Algorithm, string Challenge, long Maxnumber, string Salt, string Signature);

    /// <summary>The solution the browser sends back: these fields as JSON, base64-encoded.</summary>
    public sealed record SolutionBody(string Algorithm, string Challenge, long Number, string Salt, string Signature);

    public static async Task<ChallengeBody> FetchAsync(HttpClient client)
    {
        var response = await client.GetAsync(ChallengeUri, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChallengeBody>(Ct))!;
    }

    /// <summary>Fetches a challenge and returns its solution, ready for the <c>captcha</c> field.</summary>
    public static async Task<string> SolveAsync(HttpClient client) => Encode(Solve(await FetchAsync(client)));

    /// <summary>Finds the number whose hash with the salt is the challenge, trying 0 to the maximum in turn.</summary>
    public static SolutionBody Solve(ChallengeBody challenge)
    {
        for (long number = 0; number <= challenge.Maxnumber; number++)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(challenge.Salt + number.ToString(CultureInfo.InvariantCulture)));
            if (Convert.ToHexStringLower(hash) == challenge.Challenge)
            {
                return new SolutionBody(challenge.Algorithm, challenge.Challenge, number, challenge.Salt, challenge.Signature);
            }
        }

        throw new InvalidOperationException("The challenge has no solution up to its maximum number.");
    }

    public static string Encode(SolutionBody solution) =>
        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(solution, JsonSerializerOptions.Web));
}
