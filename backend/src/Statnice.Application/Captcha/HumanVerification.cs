using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Statnice.Application.Captcha;

/// <summary>
/// Checks that a request comes from a human (L2, ADR-0008): a visitor must send the solution of a challenge this
/// server issued (<see cref="IssueChallengeHandler"/>) that is well-formed, signed with our key, not expired, solved
/// and not used before; the admin needs none. Any use case a bot could abuse calls it after validating the request and
/// before anything that costs (the daily cap, the rate limit, AI calls).
/// </summary>
public sealed partial class HumanVerification(
    IOptions<CaptchaOptions> options, IUsedChallenges usedChallenges, TimeProvider clock, ILogger<HumanVerification> logger)
{
    /// <summary>Whether the requester passes; a passing visitor's challenge cannot be used again.</summary>
    public async Task<bool> PassesAsync(Requester requester, CancellationToken cancellationToken)
    {
        if (requester is not Requester.Visitor(var solution))
        {
            return true;
        }

        var failure = await CheckAsync(solution, cancellationToken);
        if (failure is not null)
        {
            LogRefused(failure.Value);
        }

        return failure is null;
    }

    private async Task<CaptchaFailure?> CheckAsync(string? encoded, CancellationToken cancellationToken)
    {
        if (Decode(encoded) is not { } solution)
        {
            return CaptchaFailure.Malformed;
        }

        if (!ProofOfWork.AreEqual(solution.Signature, ProofOfWork.Signature(solution.Challenge, options.Value.HmacKey!)))
        {
            return CaptchaFailure.WrongSignature;
        }

        // The signature covers the challenge, which covers the salt and its expiry: none of them can be altered.
        if (ProofOfWork.ExpiresAt(solution.Salt) is not { } expiresAt || expiresAt <= clock.GetUtcNow())
        {
            return CaptchaFailure.Expired;
        }

        if (!ProofOfWork.AreEqual(ProofOfWork.Challenge(solution.Salt, solution.Number), solution.Challenge))
        {
            return CaptchaFailure.Unsolved;
        }

        return await usedChallenges.TryUseAsync(solution.Challenge, expiresAt, cancellationToken)
            ? null
            : CaptchaFailure.Replayed;
    }

    /// <summary>The solution the browser sent: its fields as JSON, base64-encoded; <c>null</c> when it is not one.</summary>
    private static Solution? Decode(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return null;
        }

        try
        {
            var solution = JsonSerializer.Deserialize<Solution>(
                Encoding.UTF8.GetString(Convert.FromBase64String(encoded)), JsonSerializerOptions.Web);
            return solution is { Algorithm: ProofOfWork.Algorithm, Challenge: not null, Salt: not null, Signature: not null, Number: >= 0 }
                ? solution
                : null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    private sealed record Solution(string? Algorithm, string? Challenge, long Number, string? Salt, string? Signature);

    private enum CaptchaFailure
    {
        Malformed,
        WrongSignature,
        Expired,
        Unsolved,
        Replayed,
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "A request was refused: its CAPTCHA solution is {Failure}.")]
    private partial void LogRefused(CaptchaFailure failure);
}
