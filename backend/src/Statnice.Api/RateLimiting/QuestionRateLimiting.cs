using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Statnice.Api.Endpoints.Chat;

namespace Statnice.Api.RateLimiting;

/// <summary>
/// The per-IP limit on questions (F9), on the built-in rate-limiting middleware: each client address
/// (from <c>X-Forwarded-For</c>, see <c>UseForwardedHeaders</c>) gets its own fixed window; the logged-in
/// admin is not limited. A rejected question gets 429 with code <c>rateLimited</c>, <c>retryAt</c> and
/// <c>Retry-After</c>. Only counts are kept, never the questions.
/// </summary>
internal static class QuestionRateLimiting
{
    /// <summary>The policy of <c>POST /api/chat</c>.</summary>
    public const string Policy = "questions";

    public static IServiceCollection AddQuestionRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<QuestionRateLimitOptions>()
            .Bind(configuration.GetSection(QuestionRateLimitOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<QuestionRateLimitOptions>, QuestionRateLimitOptionsValidator>();

        services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(Policy, Partition);
            limiter.OnRejected = RejectAsync;
        });
        return services;
    }

    private static RateLimitPartition<string> Partition(HttpContext context)
    {
        // The admin tests the chat freely; there is only one account, so any signed-in user is the admin.
        if (context.User.Identity?.IsAuthenticated == true)
        {
            return RateLimitPartition.GetNoLimiter("admin");
        }

        var options = context.RequestServices.GetRequiredService<IOptions<QuestionRateLimitOptions>>().Value;
        var clock = context.RequestServices.GetRequiredService<TimeProvider>();
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.Get(
            $"ip:{address}", _ => new ClockedFixedWindowRateLimiter(options.PermitLimit, options.Window, clock));
    }

    private static async ValueTask RejectAsync(OnRejectedContext rejected, CancellationToken cancellationToken)
    {
        var context = rejected.HttpContext;
        var retryAfter = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var left) ? left : TimeSpan.Zero;
        var retryAt = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow() + retryAfter;
        context.Response.Headers.RetryAfter =
            Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        await TypedResults.Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too many questions from this address; ask again after retryAt.",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = QuestionRejectionCodes.RateLimited,
                    ["retryAt"] = retryAt,
                })
            .ExecuteAsync(context);
    }
}
