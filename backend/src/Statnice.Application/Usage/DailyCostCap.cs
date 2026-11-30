using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Domain.Usage;

namespace Statnice.Application.Usage;

/// <summary>
/// The daily cap on AI cost (F9). Every AI call is recorded in the usage ledger with what the provider
/// charged for it; once the calls of the current day cost <see cref="CostCapOptions.DailyLimit"/> or more,
/// the cap is reached and questions are refused. The day runs from midnight to midnight in
/// <see cref="TimeZone"/>, so it has 23 or 25 hours when the clocks change.
/// </summary>
/// <remarks>
/// Questions asked at the same moment are all checked before any of them is recorded, so the total can end a
/// little above the limit; the credit limit on the OpenRouter key is the hard backstop.
/// </remarks>
public sealed partial class DailyCostCap(
    IUsageLedger ledger,
    IOptions<CostCapOptions> options,
    TimeProvider clock,
    ILogger<DailyCostCap> logger)
{
    /// <summary>The time zone whose midnight starts a new day.</summary>
    public static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague");

    /// <summary>Records an AI call; a call the provider reported no cost for counts as costing nothing.</summary>
    public async Task RecordAsync(AiCallKind kind, decimal? cost, CancellationToken cancellationToken)
    {
        if (cost is null)
        {
            LogNoCost(kind);
        }
        else
        {
            LogRecorded(kind, cost.Value);
        }

        await ledger.RecordAsync(new UsageEntry(kind, cost ?? 0m, clock.GetUtcNow()), cancellationToken);
    }

    /// <summary>What today's AI calls have cost so far, against the limit.</summary>
    public async Task<DailySpending> CheckAsync(CancellationToken cancellationToken)
    {
        var (start, end) = Today(clock.GetUtcNow());
        var total = await ledger.TotalAsync(start, end, cancellationToken);
        return new DailySpending(total.Calls, total.Cost, options.Value.DailyLimit);
    }

    /// <summary>Logs that a question was refused because of the cap, with today's spending but not the question.</summary>
    public void LogRefused(DailySpending spending) => LogCapReached(spending.Calls, spending.Cost, spending.Limit);

    /// <summary>The start and end of the day in <see cref="TimeZone"/> that <paramref name="now"/> falls in.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End) Today(DateTimeOffset now)
    {
        var date = TimeZoneInfo.ConvertTime(now, TimeZone).Date;
        return (MidnightAt(date), MidnightAt(date.AddDays(1)));
    }

    // Prague's clocks change at 02:00 and 03:00, so midnight always exists and is never ambiguous.
    private static DateTimeOffset MidnightAt(DateTime date) =>
        new(date, TimeZone.GetUtcOffset(date));

    [LoggerMessage(LogLevel.Information, "Recorded an AI call ({Kind}) costing {Cost} USD")]
    private partial void LogRecorded(AiCallKind kind, decimal cost);

    [LoggerMessage(LogLevel.Warning, "The AI provider reported no cost for an AI call ({Kind}); it counts as costing 0 USD")]
    private partial void LogNoCost(AiCallKind kind);

    [LoggerMessage(LogLevel.Warning, "Refused a question: today's {Calls} AI calls cost {Cost} USD, which reached the daily cap of {Limit} USD")]
    private partial void LogCapReached(int calls, decimal cost, decimal limit);
}

/// <summary>Today's AI calls, what they cost, and the daily limit.</summary>
public sealed record DailySpending(int Calls, decimal Cost, decimal Limit)
{
    /// <summary>Whether today's calls cost the limit or more, so no more questions are answered today.</summary>
    public bool IsReached => Cost >= Limit;
}
