namespace Statnice.Application.Admin;

/// <summary>
/// Use case: the admin logs in. Every failure, including a locked-out account, gives the same result,
/// so a visitor cannot tell a wrong user name from a wrong password or learn that the account exists.
/// </summary>
public sealed class LogInHandler(IAdminSignIn signIn)
{
    public async Task<LogInResult> HandleAsync(AdminCredentials credentials, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credentials.UserName) || string.IsNullOrEmpty(credentials.Password))
        {
            return LogInResult.Rejected;
        }

        var outcome = await signIn.SignInAsync(credentials, cancellationToken);
        return outcome == SignInOutcome.Succeeded ? LogInResult.Succeeded : LogInResult.Rejected;
    }
}

public enum LogInResult
{
    Succeeded,
    Rejected,
}
