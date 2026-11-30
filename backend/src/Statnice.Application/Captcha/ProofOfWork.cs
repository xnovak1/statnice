using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Statnice.Application.Captcha;

/// <summary>
/// The ALTCHA proof-of-work scheme (ADR-0008), as the browser's solver (<c>altcha-lib</c>) expects it: the challenge
/// is the hex SHA-256 of the salt followed by the secret number in decimal, and the signature is the hex
/// HMAC-SHA256 of the challenge under the key (as UTF-8). The salt carries its expiry as <c>?expires=</c> Unix
/// seconds and ends with <c>&amp;</c>, so the number cannot be spliced into its parameters.
/// </summary>
internal static class ProofOfWork
{
    public const string Algorithm = "SHA-256";

    private const string ExpiresParameter = "expires=";

    public static string Salt(DateTimeOffset expiresAt) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12))}?{ExpiresParameter}{expiresAt.ToUnixTimeSeconds()}&");

    public static string Challenge(string salt, long number) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(salt + number.ToString(CultureInfo.InvariantCulture))));

    public static string Signature(string challenge, string hmacKey) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(hmacKey), Encoding.UTF8.GetBytes(challenge)));

    /// <summary>When a challenge with this salt expires, or <c>null</c> when the salt carries no valid expiry.</summary>
    public static DateTimeOffset? ExpiresAt(string salt)
    {
        var query = salt.IndexOf('?', StringComparison.Ordinal);
        if (query < 0)
        {
            return null;
        }

        foreach (var parameter in salt[(query + 1)..].Split('&'))
        {
            if (parameter.StartsWith(ExpiresParameter, StringComparison.Ordinal)
                && long.TryParse(parameter[ExpiresParameter.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            {
                return DateTimeOffset.FromUnixTimeSeconds(seconds);
            }
        }

        return null;
    }

    /// <summary>Compares two hex digests in constant time, so the comparison reveals nothing about the expected one.</summary>
    public static bool AreEqual(string actual, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actual), Encoding.ASCII.GetBytes(expected));
}
