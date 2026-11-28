using System.Security.Claims;

namespace Statnice.Api.Endpoints.Admin;

/// <summary>
/// Admin-only endpoints; every one requires the logged-in admin and returns 401 to visitors.
/// The overview is a placeholder that the document and topic tickets replace.
/// </summary>
internal static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdmin(this IEndpointRouteBuilder routes)
    {
        var admin = routes.MapGroup("/admin").WithTags("Admin").RequireAuthorization();

        admin.MapGet("/overview", GetOverview)
            .WithName("GetAdminOverview")
            .Produces(StatusCodes.Status401Unauthorized)
            .WithSummary("Placeholder admin page data.");

        return routes;
    }

    private static AdminOverviewResponse GetOverview(ClaimsPrincipal user) => new(user.Identity!.Name!);
}

/// <summary>Placeholder admin overview.</summary>
public sealed record AdminOverviewResponse(string UserName);
