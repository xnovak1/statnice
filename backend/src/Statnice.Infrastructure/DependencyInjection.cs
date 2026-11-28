using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Statnice.Application.Admin;
using Statnice.Application.SystemStatus;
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

        return services;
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
