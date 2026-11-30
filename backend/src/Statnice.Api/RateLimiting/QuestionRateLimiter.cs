using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Statnice.Api.Endpoints.Chat;

namespace Statnice.Api.RateLimiting;

/// <summary>
/// The per-IP limit on questions (F9): each client address (from <c>X-Forwarded-For</c>, see
/// <c>UseForwardedHeaders</c>) gets its own fixed window (<see cref="ClockedFixedWindowRateLimiter"/>); the
/// logged-in admin is not limited. The chat endpoint takes a permit only once a question has passed every other
/// check, so invalid questions and those refused for the daily cap do not use up the limit; this is why it is not
/// the rate-limiting middleware, which runs before the endpoint. A rejected question gets 429 with code
/// <c>rateLimited</c>, <c>retryAt</c> and <c>Retry-After</c>. Only counts are kept, never the questions.
/// </summary>
internal sealed class QuestionRateLimiter(IOptions<QuestionRateLimitOptions> options, TimeProvider clock) : IDisposable
{
    private readonly PartitionedRateLimiter<HttpContext> _limiter = PartitionedRateLimiter.Create<HttpContext, string>(
        context => Partition(context, options.Value, clock));

    /// <summary>Takes a permit for a question; <c>null</c> when it may be asked, else the 429 to answer with.</summary>
    public ProblemHttpResult? TryAcquire(HttpContext context)
    {
        using var lease = _limiter.AttemptAcquire(context);
        if (lease.IsAcquired)
        {
            return null;
        }

        var retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var left) ? left : TimeSpan.Zero;
        context.Response.Headers.RetryAfter =
            Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        return TypedResults.Problem(
            statusCode: StatusCodes.Status429TooManyRequests,
            title: "Too many questions from this address; ask again after retryAt.",
            extensions: new Dictionary<string, object?>
            {
                ["code"] = QuestionRejectionCodes.RateLimited,
                ["retryAt"] = clock.GetUtcNow() + retryAfter,
            });
    }

    public void Dispose() => _limiter.Dispose();

    private static RateLimitPartition<string> Partition(HttpContext context, QuestionRateLimitOptions options, TimeProvider clock)
    {
        // The admin tests the chat freely; there is only one account, so any signed-in user is the admin.
        if (context.User.Identity?.IsAuthenticated == true)
        {
            return RateLimitPartition.GetNoLimiter("admin");
        }

        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.Get(
            $"ip:{address}", _ => new ClockedFixedWindowRateLimiter(options.PermitLimit, options.Window, clock));
    }
}

internal static class QuestionRateLimiting
{
    public static IServiceCollection AddQuestionRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<QuestionRateLimitOptions>()
            .Bind(configuration.GetSection(QuestionRateLimitOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<QuestionRateLimitOptions>, QuestionRateLimitOptionsValidator>();
        services.AddSingleton<QuestionRateLimiter>();
        return services;
    }
}
