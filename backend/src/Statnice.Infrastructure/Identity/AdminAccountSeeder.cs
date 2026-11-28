using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Statnice.Application.Admin;

namespace Statnice.Infrastructure.Identity;

/// <summary>
/// Creates the admin account from configuration when the host starts. Registered after
/// <see cref="Persistence.DatabaseMigrator"/>, so the Identity tables exist by then.
/// </summary>
internal sealed class AdminAccountSeeder(IServiceScopeFactory scopeFactory, IOptions<AdminOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<EnsureAdminAccountHandler>();
        var admin = options.Value;
        await handler.HandleAsync(new AdminCredentials(admin.UserName!, admin.Password!), cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
