namespace Statnice.Application.Admin;

/// <summary>User name and password of the single admin account (F7).</summary>
public sealed record AdminCredentials(string UserName, string Password)
{
    /// <summary>Keeps the password out of logs and exception messages.</summary>
    public override string ToString() => $"AdminCredentials {{ UserName = {UserName} }}";
}
