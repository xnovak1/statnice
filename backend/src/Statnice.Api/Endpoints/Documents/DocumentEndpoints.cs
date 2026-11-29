using Microsoft.AspNetCore.Http.Features;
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
            .WithSummary("Downloads the document's stored file (a PDF for Word uploads) under its uploaded name.");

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
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Uploads a PDF or Word document and processes it; Word is converted to PDF. It ends ready or failed.");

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
        HttpRequest request, UploadDocumentHandler handler, IOptions<UploadOptions> uploadOptions, CancellationToken cancellationToken)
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
        try
        {
            var form = await request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = maxRequestBytes }, cancellationToken);
            file = form.Files.GetFile("file");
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

        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(new UploadedFile(file.FileName, file.Length, content), cancellationToken);
        return result switch
        {
            UploadResult.Uploaded(var document) => TypedResults.Created($"/api/documents/{document.Id}", document.ToAdminResponse()),
            UploadResult.Rejected(UploadRejection.UnsupportedFileType) => Rejected(
                StatusCodes.Status400BadRequest, UploadRejectionCodes.UnsupportedFileType, "Only PDF and Word files can be uploaded."),
            UploadResult.Rejected(UploadRejection.InvalidPdf) => Rejected(
                StatusCodes.Status400BadRequest, UploadRejectionCodes.InvalidPdf, "The file is not a valid PDF."),
            UploadResult.Rejected(UploadRejection.InvalidWord) => Rejected(
                StatusCodes.Status400BadRequest, UploadRejectionCodes.InvalidWord, "The file is not a valid Word document."),
            UploadResult.Rejected(UploadRejection.ConversionFailed) => Rejected(
                StatusCodes.Status503ServiceUnavailable, UploadRejectionCodes.ConversionFailed, "The Word file could not be converted to PDF; try again later."),
            UploadResult.Rejected(UploadRejection.FileTooLarge) => FileTooLarge(uploadOptions.Value),
            _ => throw new InvalidOperationException($"Unexpected upload result {result}."),
        };
    }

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
