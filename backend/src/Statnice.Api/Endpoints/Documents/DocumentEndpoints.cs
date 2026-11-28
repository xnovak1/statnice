using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Statnice.Application.Documents;

namespace Statnice.Api.Endpoints.Documents;

/// <summary>Documents: anyone lists and downloads them (F3); the admin uploads them (F2).</summary>
internal static class DocumentEndpoints
{
    public static IEndpointRouteBuilder MapDocuments(this IEndpointRouteBuilder routes)
    {
        var documents = routes.MapGroup("/documents").WithTags("Documents");

        documents.MapGet("/", ListAsync)
            .WithName("ListDocuments")
            .WithSummary("All documents, newest first.");

        documents.MapGet("/{id:guid}/file", DownloadAsync)
            .WithName("DownloadDocument")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .Produces(StatusCodes.Status404NotFound)
            .WithSummary("Downloads the document's file under its original name.");

        return routes;
    }

    /// <summary>Room for the multipart framing around the file, on top of the file size limit.</summary>
    private const long MultipartOverheadBytes = 1024 * 1024;

    /// <summary>Admin document endpoints, mapped on the admin group that requires the logged-in admin.</summary>
    public static IEndpointRouteBuilder MapAdminDocuments(this IEndpointRouteBuilder admin)
    {
        var documents = admin.MapGroup("/documents");
        var maxRequestBytes = admin.ServiceProvider.GetRequiredService<IOptions<UploadOptions>>().Value.MaxFileSizeBytes
            + MultipartOverheadBytes;

        documents.MapGet("/", ListForAdminAsync)
            .WithName("ListAdminDocuments")
            .WithSummary("All documents with their processing details, newest first.");

        documents.MapPost("/", UploadAsync)
            .WithName("UploadDocument")
            // The auth cookie is SameSite=Strict, which keeps cross-site form posts from carrying it (CSRF).
            .DisableAntiforgery()
            // Let files up to the configured limit through (Kestrel allows 30 MB by default), so the use case can
            // reject larger ones with a clear error; a request far over the limit is cut off with a bare 413.
            .WithMetadata(new RequestSizeLimitAttribute(maxRequestBytes))
            .WithFormOptions(multipartBodyLengthLimit: maxRequestBytes)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .WithSummary("Uploads a document and processes it; it ends ready or failed.");

        documents.MapGet("/{id:guid}/chunks", ListChunksAsync)
            .WithName("ListDocumentChunks")
            .WithSummary("The chunks a document was split into, in order.");

        return admin;
    }

    private static async Task<IEnumerable<DocumentResponse>> ListAsync(
        ListDocumentsHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).Select(d => d.ToResponse());

    private static async Task<Results<FileStreamHttpResult, NotFound>> DownloadAsync(
        Guid id, GetDocumentFileHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) is { } file
            ? TypedResults.File(file.Content, file.ContentType, file.FileName)
            : TypedResults.NotFound();

    private static async Task<IEnumerable<AdminDocumentResponse>> ListForAdminAsync(
        ListDocumentsHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).Select(d => d.ToAdminResponse());

    private static async Task<Results<Ok<IEnumerable<ChunkResponse>>, NotFound>> ListChunksAsync(
        Guid id, ListChunksHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) is { } chunks
            ? TypedResults.Ok(chunks.Select(c => c.ToResponse()))
            : TypedResults.NotFound();

    private static async Task<Results<Created<AdminDocumentResponse>, ProblemHttpResult>> UploadAsync(
        IFormFile? file, UploadDocumentHandler handler, IOptions<UploadOptions> uploadOptions, CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return Rejected(StatusCodes.Status400BadRequest, UploadRejectionCodes.MissingFile, "Choose a file to upload.");
        }

        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(new UploadedFile(file.FileName, file.Length, content), cancellationToken);
        return result switch
        {
            UploadResult.Uploaded(var document) => TypedResults.Created($"/api/documents/{document.Id}", document.ToAdminResponse()),
            UploadResult.Rejected(UploadRejection.UnsupportedFileType) => Rejected(
                StatusCodes.Status400BadRequest, UploadRejectionCodes.UnsupportedFileType, "Only PDF files can be uploaded."),
            UploadResult.Rejected(UploadRejection.InvalidPdf) => Rejected(
                StatusCodes.Status400BadRequest, UploadRejectionCodes.InvalidPdf, "The file is not a valid PDF."),
            UploadResult.Rejected(UploadRejection.FileTooLarge) => Rejected(
                StatusCodes.Status413PayloadTooLarge,
                UploadRejectionCodes.FileTooLarge,
                "The file is larger than the upload limit.",
                new Dictionary<string, object?> { ["maxFileSizeBytes"] = uploadOptions.Value.MaxFileSizeBytes }),
            _ => throw new InvalidOperationException($"Unexpected upload result {result}."),
        };
    }

    /// <summary>A problem response whose <c>code</c> the frontend turns into a Czech message.</summary>
    private static ProblemHttpResult Rejected(
        int status, string code, string title, Dictionary<string, object?>? extensions = null)
    {
        extensions ??= [];
        extensions["code"] = code;
        return TypedResults.Problem(statusCode: status, title: title, extensions: extensions);
    }
}
