namespace Statnice.Infrastructure.Identity;

/// <summary>Credentials the single admin account is created from at first start (section <c>Admin</c>).</summary>
public sealed class AdminOptions
{
    public const string SectionName = "Admin";

    /// <summary>Also the password policy for the Identity account, so a configured password is always accepted.</summary>
    public const int MinimumPasswordLength = 12;

    public string? UserName { get; set; }

    public string? Password { get; set; }
}
