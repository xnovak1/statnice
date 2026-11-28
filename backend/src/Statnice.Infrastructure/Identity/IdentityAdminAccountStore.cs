using Microsoft.AspNetCore.Identity;
using Statnice.Application.Admin;

namespace Statnice.Infrastructure.Identity;

/// <summary>Adapter: stores the admin account with ASP.NET Identity.</summary>
internal sealed class IdentityAdminAccountStore(UserManager<IdentityUser> users) : IAdminAccountStore
{
    public async Task<bool> ExistsAsync(string userName, CancellationToken cancellationToken) =>
        await users.FindByNameAsync(userName) is not null;

    public async Task CreateAsync(AdminCredentials credentials, CancellationToken cancellationToken)
    {
        var result = await users.CreateAsync(new IdentityUser(credentials.UserName), credentials.Password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "The admin account could not be created from the 'Admin' settings: "
                + string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
