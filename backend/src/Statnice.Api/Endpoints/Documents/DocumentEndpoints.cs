using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Statnice.Application.Documents;

namespace Statnice.Api.Endpoints.Documents;

/// <summary>Documents: anyone lists, opens and downloads them (F3); the admin uploads them (F2).</summary>
internal static class DocumentEndpoints
{
    public static IEndpointRouteBuilder MapDocuments(this IEndpointRouteBuilder routes)
    {
        var documents = routes.MapGroup("/documents").WithTags("Documents");

        documents.MapGet("/", ListAsync)
            .WithName("ListDocuments")
            .WithSummary("All documents with their exam topics, newest first; with topicId only those of that topic.");

        documents.MapGet("/{id:guid}", GetAsync)
            .WithName("GetDocument")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("A document's details with its exam topics, for the viewer, and whether its file can be opened.");

        documents.MapGet("/{id:guid}/file", DownloadAsync)
            .WithName("DownloadDocument")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .Produces(StatusCodes.Status206PartialContent, contentType: "application/pdf")
            .Produces(StatusCodes.Status200OK, contentType: "text/html")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Downloads the document's stored file (a PDF for Word uploads, sanitized HTML for HTML ones) under its uploaded name.")
            .WithDescription(
                "Supports range requests, so the viewer loads a large PDF a part at a time. A ready document has a file to "
                + "download, and one being re-indexed keeps its file; one whose file processing has not stored yet, or that failed, is "
                + "409 documentNotReady (the details' fileAvailable says which).");

        return routes;
    }

    /// <summary>Room for the multipart framing around the file, on top of the file size limit.</summary>
    private const long MultipartOverheadBytes = 1024 * 1024;

    /// <summary>Admin document endpoints, mapped on the admin group that requires the logged-in admin.</summary>
    public static IEndpointRouteBuilder MapAdminDocuments(this IEndpointRouteBuilder admin)
    {
        var documents = admin.MapGroup("/documents");
        var maxRequestBytes = MaxRequestBytes(admin.ServiceProvider.GetRequiredService<IOptions<UploadOptions>>().Value);

        documents.MapGet("/", ListForAdminAsync)
            .WithName("ListAdminDocuments")
            .WithSummary("All documents with their processing details, newest first.");

        documents.MapPost("/", UploadAsync)
            .WithName("UploadDocument")
            // The auth cookie is SameSite=Strict, which keeps cross-site form posts from carrying it (CSRF).
            .DisableAntiforgery()
            // Let files up to the configured limit through (Kestrel allows 30 MB by default); the endpoint
            // reads the form itself so that larger ones get the same clear error as the use case gives.
            .WithMetadata(new RequestSizeLimitAttribute(maxRequestBytes))
            .Accepts<UploadDocumentForm>("multipart/form-data")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .WithSummary("Uploads a PDF, HTML or Word document with its exam topics and queues it for processing; it is accepted as processing.")
            .WithDescription(
                "Only the size, the file type and the topics are checked here. A background worker then converts Word to PDF, "
                + "sanitizes HTML, extracts, chunks and embeds it: the document ends ready, or failed with the reason "
                + "(invalidPdf, invalidWord, invalidHtml, conversionFailed, noExtractableText, embeddingFailed).");

        documents.MapPost("/reindex", ReindexAsync)
            .WithName("ReindexDocuments")
            .WithSummary("Queues the outdated documents for re-indexing: rebuilding their chunks and embeddings with the current settings.")
            .WithDescription(
                "A document is outdated when the embedding model, chunk length or chunk overlap it was processed with no longer "
                + "match the configuration (ADR-0002). Each one becomes processing and a background worker rebuilds it from its "
                + "stored file; answers use its old chunks until then. It ends ready, or failed with fileUnavailable when its "
                + "file is missing or unreadable. A change of embedding dimension needs a migration instead.");

        documents.MapPut("/{id:guid}/topics", SetTopicsAsync)
            .WithName("SetDocumentTopics")
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("Replaces the exam topics a document belongs to.");

        documents.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteDocument")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Deletes a document with its file, chunks and embeddings, so answers never use or cite it again.");

        documents.MapGet("/{id:guid}/chunks", ListChunksAsync)
            .WithName("ListDocumentChunks")
            .WithSummary("The chunks a document was split into, in order.");

        return admin;
    }

    private static async Task<IEnumerable<DocumentResponse>> ListAsync(
        Guid? topicId, ListDocumentsHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(topicId, cancellationToken)).Select(d => d.ToResponse());

    private static async Task<Results<Ok<DocumentDetailsResponse>, ProblemHttpResult>> GetAsync(
        Guid id, GetDocumentHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) is { } details
            ? TypedResults.Ok(details.ToResponse())
            : DocumentNotFound();

    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAsync(
        Guid id, GetDocumentFileHandler handler, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);
        if (result is not DocumentFileResult.Found(var file))
        {
            return result is DocumentFileResult.NotReady
                ? Rejected(StatusCodes.Status409Conflict, DocumentErrorCodes.DocumentNotReady, "The document has no file yet: it is still being processed, or processing failed.")
                : DocumentNotFound();
        }

        if (file.IsHtml)
        {
            response.Headers.ContentSecurityPolicy = "sandbox";
        }

        return TypedResults.File(file.Content, file.ContentType, file.FileName, enableRangeProcessing: true);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, DeleteDocumentHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) ? TypedResults.NoContent() : DocumentNotFound();

    private static async Task<IEnumerable<AdminDocumentResponse>> ListForAdminAsync(
        ListAdminDocumentsHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).Select(d => d.ToAdminResponse());

    private static async Task<Accepted<ReindexResponse>> ReindexAsync(ReindexDocumentsHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Accepted((string?)null, new ReindexResponse(await handler.HandleAsync(cancellationToken)));

    private static async Task<Results<Ok<IEnumerable<ChunkResponse>>, NotFound>> ListChunksAsync(
        Guid id, ListChunksHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) is { } chunks
            ? TypedResults.Ok(chunks.Select(c => c.ToResponse()))
            : TypedResults.NotFound();

    private static async Task<Results<Ok<AdminDocumentResponse>, NotFound, ProblemHttpResult>> SetTopicsAsync(
        Guid id,
        SetDocumentTopicsRequest request,
        SetDocumentTopicsHandler handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, request.TopicIds ?? [], cancellationToken) switch
        {
            SetDocumentTopicsResult.Updated(var document) => TypedResults.Ok(document.ToAdminResponse()),
            SetDocumentTopicsResult.NotFound => TypedResults.NotFound(),
            SetDocumentTopicsResult.UnknownTopic => UnknownTopic(),
            var result => throw new InvalidOperationException($"Unexpected result {result}."),
        };

    private static async Task<Results<Accepted<AdminDocumentResponse>, ProblemHttpResult>> UploadAsync(
        HttpRequest request,
        UploadDocumentHandler handler,
        IOptions<UploadOptions> uploadOptions,
        CancellationToken cancellationToken)
    {
        var maxRequestBytes = MaxRequestBytes(uploadOptions.Value);
        if (request.ContentLength > maxRequestBytes)
        {
            return FileTooLarge(uploadOptions.Value);
        }

        if (!request.HasFormContentType)
        {
            return MissingFile();
        }

        IFormFile? file;
        List<Guid>? topicIds;
        try
        {
            var form = await request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = maxRequestBytes }, cancellationToken);
            file = form.Files.GetFile("file");
            topicIds = ParseTopicIds(form["topicIds"]);
        }
        catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
        {
            // The body went past the limit while being read (no or a wrong Content-Length).
            return FileTooLarge(uploadOptions.Value);
        }

        if (file is null)
        {
            return MissingFile();
        }

        if (topicIds is null)
        {
            return UnknownTopic();
        }

        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(new UploadedFile(file.FileName, file.Length, content), topicIds, cancellationToken);
        return result switch
        {
            UploadResult.Uploaded(var document) => TypedResults.Accepted(
                $"/api/documents/{document.Document.Id}", document.ToAdminResponse()),
            UploadResult.Rejected(UploadRejection.UnsupportedFileType) => Rejected(
                StatusCodes.Status400BadRequest, UploadRejectionCodes.UnsupportedFileType, "Only PDF, HTML and Word files can be uploaded."),
            UploadResult.Rejected(UploadRejection.FileTooLarge) => FileTooLarge(uploadOptions.Value),
            UploadResult.Rejected(UploadRejection.UnknownTopic) => UnknownTopic(),
            _ => throw new InvalidOperationException($"Unexpected upload result {result}."),
        };
    }

    /// <returns>The topic ids, or <c>null</c> when one is not an id at all (so no such topic exists).</returns>
    private static List<Guid>? ParseTopicIds(Microsoft.Extensions.Primitives.StringValues values)
    {
        var ids = new List<Guid>(values.Count);
        foreach (var value in values)
        {
            if (!Guid.TryParse(value, out var id))
            {
                return null;
            }

            ids.Add(id);
        }

        return ids;
    }

    /// <summary>No such document, for example because the admin deleted it; the viewer says so in Czech.</summary>
    private static ProblemHttpResult DocumentNotFound() =>
        Rejected(StatusCodes.Status404NotFound, DocumentErrorCodes.DocumentNotFound, "The document does not exist; it may have been deleted.");

    private static ProblemHttpResult UnknownTopic() =>
        Rejected(StatusCodes.Status400BadRequest, UploadRejectionCodes.UnknownTopic, "One of the topics does not exist.");

    private static long MaxRequestBytes(UploadOptions options) => options.MaxFileSizeBytes + MultipartOverheadBytes;

    private static ProblemHttpResult MissingFile() =>
        Rejected(StatusCodes.Status400BadRequest, UploadRejectionCodes.MissingFile, "Choose a file to upload.");

    private static ProblemHttpResult FileTooLarge(UploadOptions options) =>
        Rejected(
            StatusCodes.Status413PayloadTooLarge,
            UploadRejectionCodes.FileTooLarge,
            "The file is larger than the upload limit.",
            new Dictionary<string, object?> { ["maxFileSizeBytes"] = options.MaxFileSizeBytes });

    /// <summary>A problem response whose <c>code</c> the frontend turns into a Czech message.</summary>
    private static ProblemHttpResult Rejected(
        int status, string code, string title, Dictionary<string, object?>? extensions = null)
    {
        extensions ??= [];
        extensions["code"] = code;
        return TypedResults.Problem(statusCode: status, title: title, extensions: extensions);
    }
}
