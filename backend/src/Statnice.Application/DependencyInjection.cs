using Microsoft.Extensions.DependencyInjection;
using Statnice.Application.SystemStatus;

namespace Statnice.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use-case handlers.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<GetSystemStatusHandler>();
        return services;
    }
}
