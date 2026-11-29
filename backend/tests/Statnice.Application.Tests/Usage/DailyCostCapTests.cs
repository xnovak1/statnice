using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Statnice.Application.Usage;
using Statnice.Domain.Usage;

namespace Statnice.Application.Tests.Usage;

/// <summary>
/// The day of the cost cap runs from midnight to midnight in Prague, which is UTC+1 in winter (CET) and
/// UTC+2 in summer (CEST). The worked examples give instants in UTC.
/// </summary>
public sealed class DailyCostCapTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    // An ordinary winter day: 23:30 CET is 22:30 UTC, and midnight is 23:00 UTC.
    [InlineData("2026-11-20T22:30:00Z", "2026-11-20T22:59:59Z", "2026-11-20T23:00:00Z")]
    // An ordinary summer day: 23:30 CEST is 21:30 UTC, and midnight is 22:00 UTC.
    [InlineData("2026-07-15T21:30:00Z", "2026-07-15T21:59:59Z", "2026-07-15T22:00:00Z")]
    // 29 March 2026 has 23 hours: it starts at 23:00 UTC (CET) and, after the clocks go forward at 02:00,
    // ends at 22:00 UTC (CEST). Spent at 01:30 CET, it still counts at 23:59:59 CEST.
    [InlineData("2026-03-29T00:30:00Z", "2026-03-29T21:59:59Z", "2026-03-29T22:00:00Z")]
    // 25 October 2026 has 25 hours: it starts at 22:00 UTC (CEST) and, after the clocks go back at 03:00,
    // ends at 23:00 UTC (CET). Spent at 00:30 CEST, it still counts at 23:59:59 CET.
    [InlineData("2026-10-24T22:30:00Z", "2026-10-25T22:59:59Z", "2026-10-25T23:00:00Z")]
    // Spent a second before midnight CEST on 24 October, it does not count on the 25th.
    [InlineData("2026-10-24T21:59:59Z", "2026-10-24T21:59:59Z", "2026-10-24T22:00:00Z")]
    public async Task Spending_counts_until_the_next_midnight_in_Prague(string spentAt, string stillReachedAt, string resetAt)
    {
        var clock = new ManualClock(At(spentAt));
        var cap = Cap(clock, dailyLimit: 0.01m);
        await cap.RecordAsync(AiCallKind.Chat, 0.01m, Ct);

        clock.Now = At(stillReachedAt);
        Assert.True((await cap.CheckAsync(Ct)).IsReached);

        clock.Now = At(resetAt);
        Assert.False((await cap.CheckAsync(Ct)).IsReached);
    }

    [Fact]
    public async Task The_cap_is_reached_when_the_days_total_reaches_the_limit_not_before()
    {
        var clock = new ManualClock(At("2026-11-20T11:00:00Z"));
        var cap = Cap(clock, dailyLimit: 0.03m);

        await cap.RecordAsync(AiCallKind.QuestionEmbedding, 0.01m, Ct);
        await cap.RecordAsync(AiCallKind.DocumentEmbedding, 0.0199m, Ct);
        var below = await cap.CheckAsync(Ct);
        await cap.RecordAsync(AiCallKind.Chat, 0.0001m, Ct);
        var reached = await cap.CheckAsync(Ct);

        Assert.Equal(new DailySpending(2, 0.0299m, 0.03m), below);
        Assert.False(below.IsReached);
        Assert.Equal(new DailySpending(3, 0.03m, 0.03m), reached);
        Assert.True(reached.IsReached);
    }

    [Fact]
    public async Task A_call_without_a_reported_cost_is_recorded_as_costing_nothing()
    {
        var clock = new ManualClock(At("2026-11-20T11:00:00Z"));
        var cap = Cap(clock, dailyLimit: 0.01m);

        await cap.RecordAsync(AiCallKind.Chat, null, Ct);

        Assert.Equal(new DailySpending(1, 0m, 0.01m), await cap.CheckAsync(Ct));
    }

    private static DateTimeOffset At(string instant) =>
        DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static DailyCostCap Cap(TimeProvider clock, decimal dailyLimit) =>
        new(new InMemoryLedger(), Options.Create(new CostCapOptions { DailyLimit = dailyLimit }), clock, NullLogger<DailyCostCap>.Instance);

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class InMemoryLedger : IUsageLedger
    {
        private readonly List<UsageEntry> _entries = [];

        public Task RecordAsync(UsageEntry entry, CancellationToken cancellationToken)
        {
            _entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<UsageTotal> TotalAsync(DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken)
        {
            var inRange = _entries.Where(e => e.RecordedAt >= since && e.RecordedAt < until).ToList();
            return Task.FromResult(new UsageTotal(inRange.Count, inRange.Sum(e => e.Cost)));
        }
    }
}
