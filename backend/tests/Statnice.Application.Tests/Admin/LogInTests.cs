using System.Net;
using Statnice.Application.Admin;

namespace Statnice.Application.Tests.Admin;

public sealed class LogInTests
{
    private const string RightPassword = "correct horse battery staple";
    private static readonly IPAddress Attacker = IPAddress.Parse("203.0.113.7");
    private static readonly IPAddress Admin = IPAddress.Parse("198.51.100.20");

    private readonly ManualClock _clock = new();
    private readonly FakeAdminSignIn _signIn = new();
    private readonly LogInHandler _handler;

    public LogInTests()
    {
        _handler = new LogInHandler(_signIn, new LogInThrottle(_clock));
    }

    [Fact]
    public async Task Succeeds_with_the_right_credentials()
    {
        var result = await LogInAsync(Admin, RightPassword);

        Assert.Equal(LogInResult.Succeeded, result);
    }

    [Fact]
    public async Task Rejects_wrong_credentials()
    {
        var result = await LogInAsync(Admin, "wrong");

        Assert.Equal(LogInResult.Rejected, result);
    }

    [Theory]
    [InlineData("", RightPassword)]
    [InlineData("admin", "")]
    [InlineData("  ", RightPassword)]
    public async Task Rejects_blank_credentials_without_trying_to_sign_in(string userName, string password)
    {
        var result = await _handler.HandleAsync(new AdminCredentials(userName, password), Admin, TestContext.Current.CancellationToken);

        Assert.Equal(LogInResult.Rejected, result);
        Assert.Equal(0, _signIn.Attempts);
    }

    [Fact]
    public async Task Five_failed_attempts_block_that_address_even_for_the_right_password()
    {
        await FailAsync(Attacker, times: 5);

        var result = await LogInAsync(Attacker, RightPassword);

        Assert.Equal(LogInResult.Rejected, result);
        Assert.Equal(5, _signIn.Attempts);
    }

    [Fact]
    public async Task Failed_attempts_from_one_address_do_not_block_the_admin_at_another()
    {
        await FailAsync(Attacker, times: 20);

        var result = await LogInAsync(Admin, RightPassword);

        Assert.Equal(LogInResult.Succeeded, result);
    }

    [Fact]
    public async Task A_blocked_address_may_try_again_after_fifteen_minutes()
    {
        await FailAsync(Attacker, times: 5);

        _clock.Advance(TimeSpan.FromMinutes(15));

        Assert.Equal(LogInResult.Succeeded, await LogInAsync(Attacker, RightPassword));
    }

    [Fact]
    public async Task A_successful_log_in_clears_the_failed_attempts()
    {
        await FailAsync(Admin, times: 4);
        await LogInAsync(Admin, RightPassword);

        await FailAsync(Admin, times: 4);

        Assert.Equal(LogInResult.Succeeded, await LogInAsync(Admin, RightPassword));
    }

    [Fact]
    public async Task Failed_attempts_older_than_fifteen_minutes_are_forgotten()
    {
        await FailAsync(Admin, times: 4);
        _clock.Advance(TimeSpan.FromMinutes(16));

        await FailAsync(Admin, times: 4);

        Assert.Equal(LogInResult.Succeeded, await LogInAsync(Admin, RightPassword));
    }

    [Fact]
    public async Task Concurrent_attempts_from_one_address_get_at_most_five_password_checks()
    {
        _signIn.Delay = TimeSpan.FromMilliseconds(50);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => LogInAsync(Attacker, "wrong")));

        Assert.Equal(5, _signIn.Attempts);
    }

    private Task<LogInResult> LogInAsync(IPAddress client, string password) =>
        _handler.HandleAsync(new AdminCredentials("admin", password), client, TestContext.Current.CancellationToken);

    private async Task FailAsync(IPAddress client, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await LogInAsync(client, "wrong");
        }
    }

    private sealed class FakeAdminSignIn : IAdminSignIn
    {
        private int _attempts;

        public int Attempts => _attempts;

        public TimeSpan Delay { get; set; } = TimeSpan.Zero;

        public async Task<bool> SignInAsync(AdminCredentials credentials, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attempts);
            await Task.Delay(Delay, cancellationToken);
            return credentials is { UserName: "admin", Password: RightPassword };
        }

        public Task SignOutAsync() => Task.CompletedTask;
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
