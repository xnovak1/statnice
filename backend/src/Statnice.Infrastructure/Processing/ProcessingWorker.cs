using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Application.Documents.Processing;

namespace Statnice.Infrastructure.Processing;

/// <summary>
/// The background worker (L3): runs <see cref="ProcessingOptions.Concurrency"/> loops, each of which runs the next
/// processing job in a DI scope of its own (<see cref="ProcessDocumentJobHandler"/>) and, when there is none, waits
/// until an upload wakes it or <see cref="ProcessingOptions.PollInterval"/> passes. Registered after the
/// <see cref="Persistence.DatabaseMigrator"/>, so the queue's table exists by then.
/// </summary>
internal sealed partial class ProcessingWorker(
    IServiceScopeFactory scopeFactory,
    ProcessingSignal signal,
    IOptions<ProcessingOptions> options,
    ILogger<ProcessingWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, options.Value.Concurrency)
            .Select(_ => Task.Run(() => RunAsync(stoppingToken), CancellationToken.None)));

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await RunNextJobAsync(stoppingToken))
                {
                    await signal.WaitAsync(options.Value.PollInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // One failing job, or the database being away for a moment, must not stop the worker.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                // The job stays in the queue, and is claimable again once its lease runs out.
                LogFailed(exception);
                if (!await DelayAsync(options.Value.PollInterval, stoppingToken))
                {
                    return;
                }
            }
        }
    }

    private async Task<bool> RunNextJobAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ProcessDocumentJobHandler>().RunNextAsync(stoppingToken);
    }

    /// <returns>Whether the delay passed; <c>false</c> when the app is stopping.</returns>
    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(delay, stoppingToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(LogLevel.Error, "Running a processing job failed unexpectedly")]
    private partial void LogFailed(Exception exception);
}
