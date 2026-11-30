namespace Statnice.Application.Captcha;

/// <summary>
/// Who sent a request that must come from a human (L2): the logged-in <see cref="Admin"/>, who needs no CAPTCHA, or a
/// <see cref="Visitor"/> with the solution they sent, if any.
/// </summary>
public abstract record Requester
{
    private Requester()
    {
    }

    /// <summary>The logged-in admin.</summary>
    public sealed record Admin : Requester;

    /// <summary>Anyone else, with the <c>captcha</c> field of their request (a base64 ALTCHA solution).</summary>
    public sealed record Visitor(string? Solution) : Requester;
}
