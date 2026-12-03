using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Statnice.Application.Captcha;

/// <summary>
/// A proof-of-work challenge for the browser to solve (L2): find the number between 0 and <see cref="MaxNumber"/>
/// whose hash with <see cref="Salt"/> is <see cref="Hash"/>. <see cref="Signature"/> proves the server issued it.
/// </summary>
public sealed record Challenge(string Algorithm, string Hash, int MaxNumber, string Salt, string Signature);

/// <summary>
/// Use case: anyone asks for a challenge to solve before sending a question (L2). It is signed and carries its expiry,
/// so the server keeps nothing until a solution comes back (<see cref="HumanVerification"/>).
/// </summary>
public sealed class IssueChallengeHandler(IOptions<CaptchaOptions> options, TimeProvider clock)
{
    public Challenge Handle()
    {
        var settings = options.Value;
        var salt = ProofOfWork.Salt(clock.GetUtcNow() + settings.ChallengeLifetime);
        var hash = ProofOfWork.Challenge(salt, RandomNumberGenerator.GetInt32(settings.MaxNumber + 1));
        return new Challenge(ProofOfWork.Algorithm, hash, settings.MaxNumber, salt, ProofOfWork.Signature(hash, settings.HmacKey!));
    }
}
