using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Statnice.Api.RateLimiting;
using Statnice.Application.Admin;
using Statnice.Application.Captcha;
using Statnice.Application.Chat;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Application.Quiz;
using Statnice.Application.SystemStatus;
using Statnice.Application.Topics;
using Statnice.Application.Usage;
using Statnice.Infrastructure;

namespace Statnice.Api.Composition;

/// <summary>
/// Composition root: the only place in the Api that references Infrastructure
/// (enforced by <c>Statnice.Architecture.Tests</c>).
/// </summary>
internal static class StatniceRegistration
{
    /// <summary><c>__Host-</c> makes the browser insist on Secure, path <c>/</c> and no domain.</summary>
    public const string AuthCookieName = "__Host-statnice-auth";

    public static WebApplicationBuilder AddStatnice(this WebApplicationBuilder builder)
    {
        builder.Services.AddOpenApi();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
        builder.Services.AddProblemDetails();

        builder.AddAdminAuthentication();
        builder.Services.AddClientAddressFromTrustedProxies();
        builder.Services.AddQuestionRateLimiting(builder.Configuration);

        // Use cases are plain handler classes (ADR-0006); register each one here.
        builder.Services.AddScoped<GetSystemStatusHandler>();
        builder.Services.AddOptions<BuildOptions>().Bind(builder.Configuration.GetSection(BuildOptions.SectionName));
        builder.Services.AddScoped<EnsureAdminAccountHandler>();
        builder.Services.AddScoped<LogInHandler>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<LogInThrottle>();
        builder.Services.AddScoped<LogOutHandler>();
        builder.AddCostCap();
        builder.AddCaptcha();
        builder.AddDocumentUseCases();
        builder.AddTopicUseCases();
        builder.AddChatUseCases();
        builder.AddQuizUseCases();

        // The build-time OpenAPI generator starts the app without a database; adapters are not needed for it.
        if (!IsGeneratingOpenApiDocument())
        {
            builder.Services.AddInfrastructure(builder.Configuration);
        }

        return builder;
    }

    private static void AddDocumentUseCases(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<ChunkingOptions>()
            .Bind(builder.Configuration.GetSection(ChunkingOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ChunkingOptions>, ChunkingOptionsValidator>();
        builder.Services.AddOptions<UploadOptions>()
            .Bind(builder.Configuration.GetSection(UploadOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<UploadOptions>, UploadOptionsValidator>();
        builder.Services.AddOptions<ProcessingOptions>()
            .Bind(builder.Configuration.GetSection(ProcessingOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ProcessingOptions>, ProcessingOptionsValidator>();

        builder.Services.AddSingleton<Chunker>();
        builder.Services.AddScoped<DocumentFormats>();
        builder.Services.AddScoped<DocumentIndexer>();
        builder.Services.AddScoped<OutdatedDocuments>();
        builder.Services.AddScoped<ListAdminDocumentsHandler>();
        builder.Services.AddScoped<UploadDocumentHandler>();
        builder.Services.AddScoped<ProcessDocumentJobHandler>();
        builder.Services.AddScoped<ListDocumentsHandler>();
        builder.Services.AddScoped<GetDocumentHandler>();
        builder.Services.AddScoped<SetDocumentTopicsHandler>();
        builder.Services.AddScoped<ListChunksHandler>();
        builder.Services.AddScoped<GetDocumentFileHandler>();
        builder.Services.AddScoped<DeleteDocumentHandler>();
        builder.Services.AddScoped<WarnAboutOutdatedDocumentsHandler>();
        builder.Services.AddScoped<ReindexDocumentsHandler>();
    }

    /// <summary>The daily cap on AI cost (F9), which every AI call is recorded towards.</summary>
    private static void AddCostCap(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<CostCapOptions>()
            .Bind(builder.Configuration.GetSection(CostCapOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<CostCapOptions>, CostCapOptionsValidator>();
        builder.Services.AddScoped<DailyCostCap>();
    }

    /// <summary>The CAPTCHA (L2): proof-of-work challenges a visitor solves before a question.</summary>
    private static void AddCaptcha(this WebApplicationBuilder builder)
    {
        var options = builder.Services.AddOptions<CaptchaOptions>()
            .Bind(builder.Configuration.GetSection(CaptchaOptions.SectionName));
        builder.Services.AddSingleton<IValidateOptions<CaptchaOptions>, CaptchaOptionsValidator>();

        // The build-time OpenAPI generator starts the app without secrets; it never issues a challenge.
        if (!IsGeneratingOpenApiDocument())
        {
            options.ValidateOnStart();
        }
        builder.Services.AddScoped<IssueChallengeHandler>();
        builder.Services.AddScoped<HumanVerification>();
        builder.Services.AddScoped<AiRequestGuard>();
    }

    private static void AddTopicUseCases(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<ListTopicsHandler>();
        builder.Services.AddScoped<CreateTopicHandler>();
        builder.Services.AddScoped<RenameTopicHandler>();
        builder.Services.AddScoped<DeleteTopicHandler>();
    }

    private static void AddChatUseCases(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<RetrievalOptions>()
            .Bind(builder.Configuration.GetSection(RetrievalOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<RetrievalOptions>, RetrievalOptionsValidator>();

        builder.Services.AddScoped<AskQuestionHandler>();
    }

    private static void AddQuizUseCases(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<QuizOptions>()
            .Bind(builder.Configuration.GetSection(QuizOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<QuizOptions>, QuizOptionsValidator>();

        // The quiz's random source; Random.Shared is safe to use from every request at once.
        builder.Services.TryAddSingleton(Random.Shared);
        builder.Services.AddScoped<GenerateQuizQuestionHandler>();
        builder.Services.AddScoped<EvaluateQuizAnswerHandler>();
    }

    /// <summary>Cookie authentication for the single admin (F7); Identity itself is registered by Infrastructure.</summary>
    private static void AddAdminAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies(cookies => cookies.ApplicationCookie?.Configure(options =>
            {
                options.Cookie.Name = AuthCookieName;
                options.Cookie.HttpOnly = true;
                // Always Secure, also behind the TLS-terminating proxy that talks plain HTTP to us.
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                // Strict keeps the cookie off cross-site requests, which protects the POST endpoints from CSRF.
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;

                // This is an API: answer with status codes instead of redirecting to a log-in page.
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            }));
        builder.Services.AddAuthorization();
    }

    /// <summary>
    /// Behind Coolify's proxy and our nginx (ADR-0005) the connection comes from nginx, so the client
    /// address is read from <c>X-Forwarded-For</c>. The API is reachable only on the internal Docker
    /// network, so addresses there (private ranges, loopback) are trusted proxies; the header is read
    /// from the right and the first address outside them is the client. A client cannot spoof it:
    /// whatever it puts in the header stays to the left of the address the first proxy appends.
    /// </summary>
    private static void AddClientAddressFromTrustedProxies(this IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = null;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var network in TrustedProxyNetworks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

    private static readonly string[] TrustedProxyNetworks =
    [
        "127.0.0.0/8", "::1/128", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7",
    ];

    private static bool IsGeneratingOpenApiDocument() =>
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}
