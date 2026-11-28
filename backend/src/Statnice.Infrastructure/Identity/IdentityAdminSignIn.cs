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

    public async Task<SignInOutcome> SignInAsync(AdminCredentials credentials, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(credentials.UserName);
        if (user is null)
        {
            // Hash anyway, so a wrong user name takes as long as a wrong password and does not reveal itself.
            _ = passwordHasher.HashPassword(NobodyForTiming, credentials.Password);
            return SignInOutcome.InvalidCredentials;
        }

        var result = await signInManager.PasswordSignInAsync(
            user, credentials.Password, isPersistent: false, lockoutOnFailure: true);

        return result switch
        {
            { Succeeded: true } => SignInOutcome.Succeeded,
            { IsLockedOut: true } => SignInOutcome.LockedOut,
            _ => SignInOutcome.InvalidCredentials,
        };
    }

    public Task SignOutAsync() => signInManager.SignOutAsync();
}
