using Statnice.Application.SystemStatus;

namespace Statnice.Api.Endpoints.SystemStatus;

internal static class SystemStatusEndpoints
{
    public static IEndpointRouteBuilder MapSystemStatus(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/status", GetStatusAsync)
            .WithName("GetSystemStatus")
            .WithTags("System")
            .WithSummary("Application name, the commit it was built from and database readiness.");
        return routes;
    }

    private static async Task<SystemStatusResponse> GetStatusAsync(
        GetSystemStatusHandler handler, CancellationToken cancellationToken)
    {
        var status = await handler.HandleAsync(cancellationToken);
        return new SystemStatusResponse(
            status.ApplicationName,
            new DatabaseStatusResponse(ToResponse(status.Database.State), status.Database.PgvectorVersion),
            status.Commit);
    }

    private static DatabaseStateResponse ToResponse(DatabaseState state) => state switch
    {
        DatabaseState.Ready => DatabaseStateResponse.Ready,
        DatabaseState.MissingPgvector => DatabaseStateResponse.MissingPgvector,
        DatabaseState.Unavailable => DatabaseStateResponse.Unavailable,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
    };
}
