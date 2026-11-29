using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Statnice.Application.Documents;

namespace Statnice.Infrastructure.Documents;

/// <summary>
/// Warns at startup when documents are outdated (ADR-0002). Registered after
/// <see cref="Persistence.DatabaseMigrator"/>, so the tables exist by then.
/// </summary>
internal sealed class OutdatedDocumentsWarning(IServiceScopeFactory scopeFactory) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WarnAboutOutdatedDocumentsHandler>().HandleAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
