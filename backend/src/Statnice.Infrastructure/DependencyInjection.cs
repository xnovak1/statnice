using System.ClientModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenAI;
using Statnice.Application.Admin;
using Statnice.Application.Chat;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Application.SystemStatus;
using Statnice.Infrastructure.Ai;
using Statnice.Infrastructure.Chat;
using Statnice.Infrastructure.Documents;
using Statnice.Infrastructure.Identity;
using Statnice.Infrastructure.Persistence;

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
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IPdfTextExtractor, PdfPigTextExtractor>();
        services.AddSingleton<ITokenCounter, TiktokenTokenCounter>();
        services.AddScoped<IPassageSearch, PassageSearch>();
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
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            return provider.GetRequiredService<OpenAIClient>()
                .GetEmbeddingClient(options.EmbeddingModel)
                .AsIEmbeddingGenerator();
        });
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            return provider.GetRequiredService<OpenAIClient>()
                .GetChatClient(options.ChatModel)
                .AsIChatClient();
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
