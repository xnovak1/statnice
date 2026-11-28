using System.Net;
using Microsoft.AspNetCore.Http.HttpResults;
using Statnice.Application.Admin;

namespace Statnice.Api.Endpoints.Auth;

/// <summary>Admin log-in, log-out and who-am-I (F7). There is deliberately no registration endpoint.</summary>
internal static class AuthEndpoints
{
    /// <summary>One message for every failed log-in, so it reveals neither which field was wrong nor a block.</summary>
    public const string LogInFailedTitle = "Invalid user name or password.";

    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder routes)
    {
        var auth = routes.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/login", LogInAsync)
            .WithName("LogIn")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("Logs the admin in and sets the authentication cookie.");

        auth.MapPost("/logout", LogOutAsync)
            .WithName("LogOut")
            .WithSummary("Logs the admin out and clears the authentication cookie.");

        auth.MapGet("/me", GetCurrentUser)
            .WithName("GetCurrentUser")
            .WithSummary("Whether the admin is logged in, and as whom.");

        return routes;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LogInAsync(
        LogInRequest request, LogInHandler handler, HttpContext context, CancellationToken cancellationToken)
    {
        // The real client address: UseForwardedHeaders has resolved it from X-Forwarded-For set by the trusted proxies.
        var client = context.Connection.RemoteIpAddress ?? IPAddress.None;
        var result = await handler.HandleAsync(
            new AdminCredentials(request.UserName ?? string.Empty, request.Password ?? string.Empty),
            client,
            cancellationToken);

        return result == LogInResult.Succeeded
            ? TypedResults.NoContent()
            : TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: LogInFailedTitle);
    }

    private static async Task<NoContent> LogOutAsync(LogOutHandler handler)
    {
        await handler.HandleAsync();
        return TypedResults.NoContent();
    }

    private static CurrentUserResponse GetCurrentUser(HttpContext context)
    {
        var identity = context.User.Identity;
        return identity is { IsAuthenticated: true }
            ? new CurrentUserResponse(true, identity.Name)
            : new CurrentUserResponse(false, null);
    }
}
