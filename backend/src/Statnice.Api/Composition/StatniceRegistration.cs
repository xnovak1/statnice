using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Statnice.Application.Admin;
using Statnice.Application.SystemStatus;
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

        // Use cases are plain handler classes (ADR-0006); register each one here.
        builder.Services.AddScoped<GetSystemStatusHandler>();
        builder.Services.AddScoped<EnsureAdminAccountHandler>();
        builder.Services.AddScoped<LogInHandler>();
        builder.Services.AddScoped<LogOutHandler>();

        // The build-time OpenAPI generator starts the app without a database; adapters are not needed for it.
        if (!IsGeneratingOpenApiDocument())
        {
            builder.Services.AddInfrastructure(builder.Configuration);
        }

        return builder;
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

    private static bool IsGeneratingOpenApiDocument() =>
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}
