namespace Statnice.Api.Tests;

/// <summary>
/// The app's clock in API tests: it runs like the real one, so timestamps keep their order, but a test can
/// move it forward with <see cref="Advance"/>, e.g. past the end of a rate-limit window.
/// </summary>
public sealed class FakeClock : TimeProvider
{
    private long _offsetTicks;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref _offsetTicks));

    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);

    /// <summary>Moves the clock to <paramref name="now"/>, from where it runs on.</summary>
    public void Set(DateTimeOffset now) => Interlocked.Exchange(ref _offsetTicks, (now - DateTimeOffset.UtcNow).Ticks);
}
