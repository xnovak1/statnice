namespace Statnice.Application.Admin;

/// <summary>
/// Use case: at start, create the admin account from the configured credentials unless it already exists.
/// There is no registration, so this is the only way an account is created.
/// </summary>
public sealed class EnsureAdminAccountHandler(IAdminAccountStore accounts)
{
    public async Task HandleAsync(AdminCredentials configured, CancellationToken cancellationToken)
    {
        if (!await accounts.ExistsAsync(configured.UserName, cancellationToken))
        {
            await accounts.CreateAsync(configured, cancellationToken);
        }
    }
}
