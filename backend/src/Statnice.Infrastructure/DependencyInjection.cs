using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Statnice.Application.SystemStatus;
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

        services.AddHostedService<DatabaseMigrator>();
        services.AddScoped<IDatabaseProbe, PostgresDatabaseProbe>();

        return services;
    }
}
