namespace Statnice.Application.Admin;

/// <summary>Port: where the admin account is stored (ASP.NET Identity in Infrastructure).</summary>
public interface IAdminAccountStore
{
    Task<bool> ExistsAsync(string userName, CancellationToken cancellationToken);

    Task CreateAsync(AdminCredentials credentials, CancellationToken cancellationToken);
}
