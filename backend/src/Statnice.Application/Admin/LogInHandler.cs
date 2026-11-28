using System.Net;

namespace Statnice.Application.Admin;

/// <summary>
/// Use case: the admin logs in. Every failure, including a blocked address, gives the same result,
/// so a visitor cannot tell a wrong user name from a wrong password or learn that the account exists.
/// </summary>
public sealed class LogInHandler(IAdminSignIn signIn, LogInThrottle throttle)
{
    public async Task<LogInResult> HandleAsync(
        AdminCredentials credentials, IPAddress client, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credentials.UserName) || string.IsNullOrEmpty(credentials.Password))
        {
            return LogInResult.Rejected;
        }

        if (!throttle.TryStartAttempt(client))
        {
            return LogInResult.Rejected;
        }

        if (!await signIn.SignInAsync(credentials, cancellationToken))
        {
            return LogInResult.Rejected;
        }

        throttle.Succeeded(client);
        return LogInResult.Succeeded;
    }
}

public enum LogInResult
{
    Succeeded,
    Rejected,
}
