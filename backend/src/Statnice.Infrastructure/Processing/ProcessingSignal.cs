namespace Statnice.Infrastructure.Processing;

/// <summary>
/// Wakes an idle <see cref="ProcessingWorker"/> as soon as a job is queued in this process, so a fresh upload does
/// not wait for the next poll. Jobs queued elsewhere are still found by polling.
/// </summary>
internal sealed class ProcessingSignal : IDisposable
{
    private readonly SemaphoreSlim _jobQueued = new(0);

    public void Notify() => _jobQueued.Release();

    /// <summary>Waits until a job is queued, or the poll interval has passed.</summary>
    public async Task WaitAsync(TimeSpan pollInterval, CancellationToken cancellationToken) =>
        await _jobQueued.WaitAsync(pollInterval, cancellationToken);

    public void Dispose() => _jobQueued.Dispose();
}
