namespace Statnice.Application.Admin;

/// <summary>Port: checks the admin's credentials and starts or ends their session (ASP.NET Identity cookie).</summary>
public interface IAdminSignIn
{
    /// <summary>Checks the credentials; counts a failure towards the lockout and signs in on success.</summary>
    Task<SignInOutcome> SignInAsync(AdminCredentials credentials, CancellationToken cancellationToken);

    Task SignOutAsync();
}

public enum SignInOutcome
{
    Succeeded,
    InvalidCredentials,
    LockedOut,
}
