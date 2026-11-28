namespace Statnice.Application.Admin;

/// <summary>Port: checks the admin's credentials and starts or ends their session (ASP.NET Identity cookie).</summary>
public interface IAdminSignIn
{
    /// <summary>Signs the admin in when the credentials are right; returns whether it did.</summary>
    Task<bool> SignInAsync(AdminCredentials credentials, CancellationToken cancellationToken);

    Task SignOutAsync();
}
