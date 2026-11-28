namespace Statnice.Api.Endpoints.Auth;

/// <summary>Admin log-in form.</summary>
public sealed record LogInRequest(string? UserName, string? Password);

/// <summary>Who is using the app: a visitor, or the logged-in admin.</summary>
/// <param name="IsAuthenticated">Whether the admin is logged in.</param>
/// <param name="UserName">The admin's user name, when logged in.</param>
public sealed record CurrentUserResponse(bool IsAuthenticated, string? UserName);
