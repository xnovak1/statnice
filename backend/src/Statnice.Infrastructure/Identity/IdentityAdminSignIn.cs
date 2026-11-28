using Microsoft.AspNetCore.Identity;
using Statnice.Application.Admin;

namespace Statnice.Infrastructure.Identity;

/// <summary>Adapter: signs the admin in and out with ASP.NET Identity and its authentication cookie.</summary>
internal sealed class IdentityAdminSignIn(
    UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signInManager,
    IPasswordHasher<IdentityUser> passwordHasher) : IAdminSignIn
{
    private static readonly IdentityUser NobodyForTiming = new("nobody");

    public async Task<bool> SignInAsync(AdminCredentials credentials, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(credentials.UserName);
        if (user is null)
        {
            // Hash anyway, so a wrong user name takes as long as a wrong password and does not reveal itself.
            _ = passwordHasher.HashPassword(NobodyForTiming, credentials.Password);
            return false;
        }

        // No account lockout: failed attempts are limited per client address instead (LogInThrottle, ADR-0007).
        var result = await signInManager.PasswordSignInAsync(
            user, credentials.Password, isPersistent: false, lockoutOnFailure: false);
        return result.Succeeded;
    }

    public Task SignOutAsync() => signInManager.SignOutAsync();
}
