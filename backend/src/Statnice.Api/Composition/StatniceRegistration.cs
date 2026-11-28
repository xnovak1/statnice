using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Statnice.Application;
using Statnice.Infrastructure;

namespace Statnice.Api.Composition;

/// <summary>
/// Composition root: the only place in the Api that references Infrastructure
/// (enforced by <c>Statnice.Architecture.Tests</c>).
/// </summary>
internal static class StatniceRegistration
{
    public static WebApplicationBuilder AddStatnice(this WebApplicationBuilder builder)
    {
        builder.Services.AddOpenApi();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

        builder.Services.AddApplication();

        // The build-time OpenAPI generator starts the app without a database; adapters are not needed for it.
        if (!IsGeneratingOpenApiDocument())
        {
            builder.Services.AddInfrastructure(builder.Configuration);
        }

        return builder;
    }

    private static bool IsGeneratingOpenApiDocument() =>
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}
