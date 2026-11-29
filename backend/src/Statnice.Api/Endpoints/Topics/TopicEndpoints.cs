using Microsoft.AspNetCore.Http.HttpResults;
using Statnice.Application.Topics;
using Statnice.Domain.Topics;

namespace Statnice.Api.Endpoints.Topics;

/// <summary>Exam topics (F6): anyone lists them; the admin creates, renames and deletes them.</summary>
internal static class TopicEndpoints
{
    public static IEndpointRouteBuilder MapTopics(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/topics", ListAsync)
            .WithTags("Topics")
            .WithName("ListTopics")
            .WithSummary("All exam topics, ordered by name.");

        return routes;
    }

    /// <summary>Admin topic endpoints, mapped on the admin group that requires the logged-in admin.</summary>
    public static IEndpointRouteBuilder MapAdminTopics(this IEndpointRouteBuilder admin)
    {
        var topics = admin.MapGroup("/topics");

        topics.MapPost("/", CreateAsync)
            .WithName("CreateTopic")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Creates an exam topic; names are unique, ignoring case.");

        topics.MapPut("/{id:guid}", RenameAsync)
            .WithName("RenameTopic")
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Renames an exam topic; names are unique, ignoring case.");

        topics.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteTopic")
            .WithSummary("Deletes an exam topic. Its documents stay; they only lose the topic.");

        return admin;
    }

    private static async Task<IEnumerable<TopicResponse>> ListAsync(ListTopicsHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).Select(t => t.ToResponse());

    private static async Task<Results<Created<TopicResponse>, ProblemHttpResult>> CreateAsync(
        TopicNameRequest request, CreateTopicHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(request.Name, cancellationToken) switch
        {
            TopicResult.Saved(var topic) => TypedResults.Created($"/api/topics/{topic.Id}", topic.ToResponse()),
            TopicResult.Rejected(var reason) => Rejected(reason),
            var result => throw new InvalidOperationException($"Unexpected topic result {result}."),
        };

    private static async Task<Results<Ok<TopicResponse>, NotFound, ProblemHttpResult>> RenameAsync(
        Guid id, TopicNameRequest request, RenameTopicHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, request.Name, cancellationToken) switch
        {
            TopicResult.Saved(var topic) => TypedResults.Ok(topic.ToResponse()),
            TopicResult.Rejected(var reason) => Rejected(reason),
            TopicResult.NotFound => TypedResults.NotFound(),
            var result => throw new InvalidOperationException($"Unexpected topic result {result}."),
        };

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        Guid id, DeleteTopicHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static ProblemHttpResult Rejected(TopicNameRejection reason) => reason switch
    {
        TopicNameRejection.Empty => Problem(StatusCodes.Status400BadRequest, TopicRejectionCodes.EmptyName, "Type the topic's name."),
        TopicNameRejection.TooLong => Problem(
            StatusCodes.Status400BadRequest,
            TopicRejectionCodes.NameTooLong,
            $"The name is longer than {ExamTopic.MaxNameLength} characters.",
            new Dictionary<string, object?> { ["maxNameLength"] = ExamTopic.MaxNameLength }),
        TopicNameRejection.Duplicate => Problem(StatusCodes.Status409Conflict, TopicRejectionCodes.DuplicateName, "A topic with this name already exists."),
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    /// <summary>A problem response whose <c>code</c> the frontend turns into a Czech message.</summary>
    private static ProblemHttpResult Problem(int status, string code, string title, Dictionary<string, object?>? extensions = null)
    {
        extensions ??= [];
        extensions["code"] = code;
        return TypedResults.Problem(statusCode: status, title: title, extensions: extensions);
    }
}
