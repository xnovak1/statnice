using Statnice.Application.Captcha;

namespace Statnice.Application.Usage;

/// <summary>
/// The last checks before a request that calls the AI provider (a chat question, a quiz question or evaluation), in
/// one order for all of them: the requester is a human (L2), then today's AI cost is under the daily cap (F9). Each
/// use case runs it after its own validation, so a visitor's CAPTCHA solution is used up only by a valid request; the
/// endpoint takes a rate-limit permit after it.
/// </summary>
public sealed class AiRequestGuard(HumanVerification humanVerification, DailyCostCap costCap)
{
    /// <returns>Why the request is refused, or <c>null</c> when it may call the AI provider.</returns>
    public async Task<AiRequestRefusal?> CheckAsync(Requester requester, CancellationToken cancellationToken)
    {
        if (!await humanVerification.PassesAsync(requester, cancellationToken))
        {
            return AiRequestRefusal.CaptchaFailed;
        }

        var spending = await costCap.CheckAsync(cancellationToken);
        if (spending.IsReached)
        {
            costCap.LogRefused(spending);
            return AiRequestRefusal.DailyCapReached;
        }

        return null;
    }
}

/// <summary>Why <see cref="AiRequestGuard"/> refused a request.</summary>
public enum AiRequestRefusal
{
    /// <summary>A visitor sent no CAPTCHA solution, or one that is invalid, expired or used before (L2).</summary>
    CaptchaFailed,

    /// <summary>Today's AI calls have cost the daily cap or more (F9).</summary>
    DailyCapReached,
}
