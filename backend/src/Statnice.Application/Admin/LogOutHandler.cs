namespace Statnice.Application.Admin;

/// <summary>Use case: the admin logs out. Logging out without a session is harmless.</summary>
public sealed class LogOutHandler(IAdminSignIn signIn)
{
    public Task HandleAsync() => signIn.SignOutAsync();
}
