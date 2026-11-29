using Statnice.Api.Endpoints.Documents;
using Statnice.Api.Endpoints.Topics;

namespace Statnice.Api.Endpoints.Admin;

/// <summary>Admin-only endpoints; every one requires the logged-in admin and returns 401 to visitors.</summary>
internal static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdmin(this IEndpointRouteBuilder routes)
    {
        var admin = routes.MapGroup("/admin")
            .WithTags("Admin")
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        admin.MapAdminDocuments();
        admin.MapAdminTopics();

        return routes;
    }
}
