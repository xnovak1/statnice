using Statnice.Application.Admin;

namespace Statnice.Application.Tests.Admin;

public sealed class LogInTests
{
    [Fact]
    public async Task Succeeds_when_the_sign_in_accepts_the_credentials()
    {
        var handler = new LogInHandler(new FakeAdminSignIn(SignInOutcome.Succeeded));

        var result = await handler.HandleAsync(new AdminCredentials("admin", "secret"), TestContext.Current.CancellationToken);

        Assert.Equal(LogInResult.Succeeded, result);
    }

    [Fact]
    public async Task Reports_a_locked_out_account_the_same_way_as_wrong_credentials()
    {
        var wrong = new LogInHandler(new FakeAdminSignIn(SignInOutcome.InvalidCredentials));
        var lockedOut = new LogInHandler(new FakeAdminSignIn(SignInOutcome.LockedOut));
        var credentials = new AdminCredentials("admin", "secret");

        var wrongResult = await wrong.HandleAsync(credentials, TestContext.Current.CancellationToken);
        var lockedOutResult = await lockedOut.HandleAsync(credentials, TestContext.Current.CancellationToken);

        Assert.Equal(LogInResult.Rejected, wrongResult);
        Assert.Equal(LogInResult.Rejected, lockedOutResult);
    }

    [Theory]
    [InlineData("", "secret")]
    [InlineData("admin", "")]
    [InlineData("  ", "secret")]
    public async Task Rejects_blank_credentials_without_trying_to_sign_in(string userName, string password)
    {
        var signIn = new FakeAdminSignIn(SignInOutcome.Succeeded);
        var handler = new LogInHandler(signIn);

        var result = await handler.HandleAsync(new AdminCredentials(userName, password), TestContext.Current.CancellationToken);

        Assert.Equal(LogInResult.Rejected, result);
        Assert.Equal(0, signIn.Attempts);
    }

    private sealed class FakeAdminSignIn(SignInOutcome outcome) : IAdminSignIn
    {
        public int Attempts { get; private set; }

        public Task<SignInOutcome> SignInAsync(AdminCredentials credentials, CancellationToken cancellationToken)
        {
            Attempts++;
            return Task.FromResult(outcome);
        }

        public Task SignOutAsync() => Task.CompletedTask;
    }
}
