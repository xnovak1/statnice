using Statnice.Api.Endpoints.Topics;
using Statnice.Application.Documents;
using Statnice.Domain.Documents;

namespace Statnice.Api.Endpoints.Documents;

/// <summary>
/// A document as visitors see it in the list (F3). <see cref="OriginalFormat"/> is the format it was uploaded
/// in and <see cref="Format"/> the format of the stored file that is downloaded: Word files are converted to PDF.
/// <see cref="Topics"/> are the exam topics it belongs to, ordered by name.
/// </summary>
public sealed record DocumentResponse(
    Guid Id,
    string Name,
    DocumentFormatResponse OriginalFormat,
    DocumentFormatResponse Format,
    DocumentStatusResponse Status,
    DateTimeOffset UploadedAt,
    IReadOnlyList<TopicResponse> Topics);

/// <summary>
/// A document's details for the viewer (F3, F4): as in the list, and <see cref="FileAvailable"/>, whether its file
/// can be opened and downloaded. That is so for a ready document and for one being re-indexed (its stored file stays),
/// but not before processing has stored the file after an upload, nor after processing failed (the download is then
/// 409 <c>documentNotReady</c>).
/// </summary>
public sealed record DocumentDetailsResponse(
    Guid Id,
    string Name,
    DocumentFormatResponse OriginalFormat,
    DocumentFormatResponse Format,
    DocumentStatusResponse Status,
    DateTimeOffset UploadedAt,
    IReadOnlyList<TopicResponse> Topics,
    bool FileAvailable);

/// <summary>
/// A document as the admin sees it: <see cref="Failure"/> says why processing failed, when the status is
/// <c>failed</c>, and <see cref="ProcessedWith"/> the settings its chunks were made with once it is ready (ADR-0002).
/// <see cref="SizeBytes"/> is the size of the stored file. <see cref="Outdated"/> is true when those settings no
/// longer match the current configuration, so the document should be re-indexed.
/// </summary>
public sealed record AdminDocumentResponse(
    Guid Id,
    string Name,
    DocumentFormatResponse OriginalFormat,
    DocumentFormatResponse Format,
    DocumentStatusResponse Status,
    DateTimeOffset UploadedAt,
    IReadOnlyList<TopicResponse> Topics,
    long SizeBytes,
    DocumentFailureResponse? Failure,
    ProcessingSettingsResponse? ProcessedWith,
    bool Outdated);

/// <summary>
/// A searchable passage of a document. <see cref="Page"/> is where it starts and <see cref="Regions"/> are
/// the boxes of its lines, in PDF points from the page's top-left corner (null and empty without pages).
/// <see cref="Anchors"/> name the elements of an HTML document it comes from, by their <c>data-anchor</c>.
/// </summary>
public sealed record ChunkResponse(
    int Index,
    string Text,
    int? Page,
    string? Heading,
    IReadOnlyList<RegionResponse> Regions,
    int EmbeddingDimensions,
    IReadOnlyList<string> Anchors);

public sealed record RegionResponse(int Page, double X, double Y, double Width, double Height);

public sealed record ProcessingSettingsResponse(string EmbeddingModel, int ChunkLength, int ChunkOverlap);

public enum DocumentFormatResponse
{
    Pdf,
    Word,
    Html,
}

public enum DocumentStatusResponse
{
    Processing,
    Ready,
    Failed,
}

/// <summary>Machine-readable reason a document failed; the frontend shows a Czech message for it.</summary>
public enum DocumentFailureResponse
{
    NoExtractableText,
    EmbeddingFailed,
    FileUnavailable,
    InvalidPdf,
    InvalidWord,
    InvalidHtml,
    ConversionFailed,
    ProcessingFailed,
}

/// <summary>How many outdated documents were queued for re-indexing; each is <c>processing</c> until it is rebuilt.</summary>
public sealed record ReindexResponse(int Queued);

/// <summary>
/// The upload form: one file in the field <c>file</c>, and the ids of the exam topics to assign it in
/// <c>topicIds</c>, one field per topic (none for a document without topics).
/// </summary>
public sealed record UploadDocumentForm(IFormFile File, IReadOnlyList<Guid>? TopicIds);

/// <summary>The exam topics a document belongs to from now on; an empty list removes them all.</summary>
public sealed record SetDocumentTopicsRequest(IReadOnlyList<Guid>? TopicIds);

/// <summary>The machine-readable <c>code</c> of a rejected upload's problem response.</summary>
public static class UploadRejectionCodes
{
    public const string MissingFile = "missingFile";
    public const string UnsupportedFileType = "unsupportedFileType";
    public const string FileTooLarge = "fileTooLarge";
    public const string UnknownTopic = "unknownTopic";
}

/// <summary>The <c>code</c> of a problem response about an existing document.</summary>
public static class DocumentErrorCodes
{
    /// <summary>There is no such document, for example because the admin deleted it.</summary>
    public const string DocumentNotFound = "documentNotFound";

    /// <summary>Processing has not stored the document's file yet, or processing failed, so it has no file to serve (L3).</summary>
    public const string DocumentNotReady = "documentNotReady";
}

internal static class DocumentContractMapping
{
    public static DocumentResponse ToResponse(this Document document) =>
        new(
            document.Id,
            document.Name,
            ToResponse(document.OriginalFormat),
            ToResponse(document.Format),
            ToResponse(document.Status),
            document.UploadedAt,
            TopicsOf(document));

    public static DocumentDetailsResponse ToResponse(this DocumentDetails details)
    {
        var document = details.Document;
        return new(
            document.Id,
            document.Name,
            ToResponse(document.OriginalFormat),
            ToResponse(document.Format),
            ToResponse(document.Status),
            document.UploadedAt,
            TopicsOf(document),
            details.FileAvailable);
    }

    /// <summary>The admin's view of a document.</summary>
    public static AdminDocumentResponse ToAdminResponse(this AdminDocument adminDocument)
    {
        var document = adminDocument.Document;
        return new(
            document.Id,
            document.Name,
            ToResponse(document.OriginalFormat),
            ToResponse(document.Format),
            ToResponse(document.Status),
            document.UploadedAt,
            TopicsOf(document),
            document.SizeBytes,
            document.Failure is { } failure ? ToResponse(failure) : null,
            document.ProcessedWith is { } settings
                ? new ProcessingSettingsResponse(settings.EmbeddingModel, settings.ChunkLength, settings.ChunkOverlap)
                : null,
            adminDocument.IsOutdated);
    }

    private static TopicResponse[] TopicsOf(Document document) => [.. document.Topics.Select(t => t.ToResponse())];

    public static ChunkResponse ToResponse(this Chunk chunk) =>
        new(
            chunk.Index,
            chunk.Text,
            chunk.Location.Page,
            chunk.Location.Heading,
            [.. chunk.Location.Regions.Select(r => r.ToResponse())],
            chunk.Embedding.Length,
            chunk.Location.Anchors);

    public static RegionResponse ToResponse(this Region region) =>
        new(region.Page, region.X, region.Y, region.Width, region.Height);

    public static DocumentFormatResponse ToResponse(this DocumentFormat format) => format switch
    {
        DocumentFormat.Pdf => DocumentFormatResponse.Pdf,
        DocumentFormat.Word => DocumentFormatResponse.Word,
        DocumentFormat.Html => DocumentFormatResponse.Html,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    private static DocumentStatusResponse ToResponse(DocumentStatus status) => status switch
    {
        DocumentStatus.Processing => DocumentStatusResponse.Processing,
        DocumentStatus.Ready => DocumentStatusResponse.Ready,
        DocumentStatus.Failed => DocumentStatusResponse.Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    private static DocumentFailureResponse ToResponse(DocumentFailure failure) => failure switch
    {
        DocumentFailure.NoExtractableText => DocumentFailureResponse.NoExtractableText,
        DocumentFailure.EmbeddingFailed => DocumentFailureResponse.EmbeddingFailed,
        DocumentFailure.FileUnavailable => DocumentFailureResponse.FileUnavailable,
        DocumentFailure.InvalidPdf => DocumentFailureResponse.InvalidPdf,
        DocumentFailure.InvalidWord => DocumentFailureResponse.InvalidWord,
        DocumentFailure.InvalidHtml => DocumentFailureResponse.InvalidHtml,
        DocumentFailure.ConversionFailed => DocumentFailureResponse.ConversionFailed,
        DocumentFailure.ProcessingFailed => DocumentFailureResponse.ProcessingFailed,
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, null),
    };
}
