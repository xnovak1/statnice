using System.ClientModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using OpenAI;
using Statnice.Application.Admin;
using Statnice.Application.Captcha;
using Statnice.Application.Chat;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Application.Quiz;
using Statnice.Application.SystemStatus;
using Statnice.Application.Topics;
using Statnice.Application.Usage;
using Statnice.Infrastructure.Ai;
using Statnice.Infrastructure.Captcha;
using Statnice.Infrastructure.Chat;
using Statnice.Infrastructure.Documents;
using Statnice.Infrastructure.Identity;
using Statnice.Infrastructure.Persistence;
using Statnice.Infrastructure.Processing;
using Statnice.Infrastructure.Quiz;
using Statnice.Infrastructure.Topics;
using Statnice.Infrastructure.Usage;

namespace Statnice.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers the adapters for the Application ports and validates their settings on start.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Configure(o => o.ConnectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();

        services.AddDbContext<StatniceDbContext>((provider, options) =>
            options.UseStatnicePostgres(
                provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString!));

        // Hosted services start in order: migrate first, then seed the admin into the migrated tables.
        services.AddHostedService<DatabaseMigrator>();
        services.AddScoped<IDatabaseProbe, PostgresDatabaseProbe>();
        services.AddScoped<IUsageLedger, UsageLedger>();
        services.AddSingleton<IUsedChallenges, InMemoryUsedChallenges>();

        services.AddAdminIdentity(configuration);
        services.AddDocuments(configuration);
        services.AddOpenRouter(configuration);

        return services;
    }

    private static void AddDocuments(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<StorageOptions>, StorageOptionsValidator>();

        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IExamTopicRepository, ExamTopicRepository>();
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IPdfTextExtractor, PdfPigTextExtractor>();
        services.AddSingleton<IHtmlTextExtractor, AngleSharpHtmlTextExtractor>();
        services.AddSingleton<ITokenCounter, TiktokenTokenCounter>();
        services.AddScoped<IPassageSearch, PassageSearch>();
        services.AddScoped<IQuizPassages, QuizPassages>();
        services.AddHostedService<OutdatedDocumentsWarning>();

        // The processing queue (L3, ADR-0009) and its worker, started after the migrator like the services above.
        services.AddSingleton<ProcessingSignal>();
        services.AddScoped<IProcessingQueue, ProcessingQueue>();
        services.AddHostedService<ProcessingWorker>();
        services.AddGotenberg(configuration);
    }

    /// <summary>Word → PDF conversion by the internal Gotenberg container.</summary>
    private static void AddGotenberg(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GotenbergOptions>()
            .Bind(configuration.GetSection(GotenbergOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<GotenbergOptions>, GotenbergOptionsValidator>();

        // Replacing the default resilience handler (from ServiceDefaults) is still marked experimental.
#pragma warning disable EXTEXP0001
        services.AddHttpClient<IPdfConverter, GotenbergPdfConverter>((provider, http) =>
            {
                http.BaseAddress = provider.GetRequiredService<IOptions<GotenbergOptions>>().Value.BaseUrl;
                // The resilience handler below times out each attempt instead.
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            // Converting a long document takes longer than the default 10 s per attempt; a failed
            // conversion is retried once.
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler()
            .Configure(options =>
            {
                // Read without validation: GotenbergOptionsValidator reports an invalid timeout on start.
                var gotenberg = configuration.GetSection(GotenbergOptions.SectionName).Get<GotenbergOptions>() ?? new();
                if (gotenberg.TimeoutSeconds <= 0)
                {
                    return;
                }

                var attempt = TimeSpan.FromSeconds(gotenberg.TimeoutSeconds);
                options.AttemptTimeout.Timeout = attempt;
                options.Retry.MaxRetryAttempts = 1;
                options.TotalRequestTimeout.Timeout = (attempt * 2) + options.Retry.Delay;
                options.CircuitBreaker.SamplingDuration = attempt * 2;
            });
#pragma warning restore EXTEXP0001
    }

    /// <summary>The AI provider (ADR-0001): the official OpenAI SDK pointed at OpenRouter, behind M.E.AI.</summary>
    private static void AddOpenRouter(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OpenRouterOptions>()
            .Bind(configuration.GetSection(OpenRouterOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<OpenRouterOptions>, OpenRouterOptionsValidator>();

        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            return new OpenAIClient(new ApiKeyCredential(options.ApiKey!), new OpenAIClientOptions { Endpoint = options.BaseUrl });
        });
        // Both adapters pass on the cost OpenRouter reports for each call, for the daily cost cap (F9).
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            return new OpenRouterEmbeddingGenerator(
                provider.GetRequiredService<OpenAIClient>().GetEmbeddingClient(options.EmbeddingModel),
                options.BaseUrl,
                options.EmbeddingModel!);
        });
        services.AddSingleton<IChatClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            return new OpenRouterCostChatClient(provider.GetRequiredService<OpenAIClient>()
                .GetChatClient(options.ChatModel)
                .AsIChatClient());
        });
    }

    private static void AddAdminIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AdminOptions>()
            .Bind(configuration.GetSection(AdminOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AdminOptions>, AdminOptionsValidator>();

        // The authentication cookie itself is configured by the Api, which owns HTTP concerns.
        services.AddIdentityCore<IdentityUser>(options =>
            {
                // No account lockout, which anyone could trigger to lock the admin out; failed log-ins
                // are limited per client address by LogInThrottle instead (ADR-0007).
                options.Lockout.AllowedForNewUsers = false;

                // Length over character classes; the configured password is checked against the same length on start.
                options.Password.RequiredLength = AdminOptions.MinimumPasswordLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
            })
            .AddSignInManager()
            .AddEntityFrameworkStores<StatniceDbContext>();

        services.AddScoped<IAdminAccountStore, IdentityAdminAccountStore>();
        services.AddScoped<IAdminSignIn, IdentityAdminSignIn>();
        services.AddHostedService<AdminAccountSeeder>();
    }
}
