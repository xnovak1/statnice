namespace Statnice.Application.Captcha;

/// <summary>
/// Port: the challenges whose solution has been accepted, so that one solution is used only once (L2). A challenge
/// needs to be remembered only until it expires; after that it is refused as expired anyway.
/// </summary>
public interface IUsedChallenges
{
    /// <summary>
    /// Marks <paramref name="challenge"/> used until <paramref name="expiresAt"/>; <c>false</c> when it already was.
    /// Atomic: of two requests with the same solution, only one gets <c>true</c>.
    /// </summary>
    Task<bool> TryUseAsync(string challenge, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}
