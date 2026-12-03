using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>Which files are accepted, where a document's file is stored and how it is served.</summary>
public static class DocumentFiles
{
    /// <returns>The format of an uploaded file by its extension, or <c>null</c> when it is not accepted.</returns>
    public static DocumentFormat? FormatOf(string fileName) => Path.GetExtension(fileName).ToUpperInvariant() switch
    {
        ".PDF" => DocumentFormat.Pdf,
        ".DOC" or ".DOCX" => DocumentFormat.Word,
        ".HTML" or ".HTM" => DocumentFormat.Html,
        _ => null,
    };

    /// <summary>Where the canonical file is stored: the PDF or sanitized HTML that is indexed and served.</summary>
    public static string StorageKey(Document document) => $"documents/{document.Id:N}{Extension(document.Format)}";

    /// <summary>
    /// Where the original upload waits for its processing job (L3), with its own extension; it is never served,
    /// and processing deletes it once the canonical file is stored.
    /// </summary>
    public static string StagingKey(Document document) =>
        $"staging/{document.Id:N}{Path.GetExtension(document.Name).ToLowerInvariant()}";

    /// <summary>
    /// Opens the document's file if visitors may get it (L3): the canonical file, once processing has stored it. A
    /// document still processing after its upload has none yet (only the staged original, which is never served); one
    /// being re-indexed keeps its stored file, which its old chunks still point to. A failed document has none to serve.
    /// The canonical file is only stored after it was validated, so it is never a half-processed one.
    /// </summary>
    /// <returns>The file, which the caller disposes, or <c>null</c>.</returns>
    public static async Task<Stream?> OpenServableAsync(Document document, IFileStorage files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(files);
        return document.Status == DocumentStatus.Failed
            ? null
            : await files.OpenReadAsync(StorageKey(document), cancellationToken);
    }

    /// <summary>The name to download the stored file under: the uploaded name, with the stored format's extension.</summary>
    public static string DownloadName(Document document) =>
        document.OriginalFormat == document.Format
            ? document.Name
            : Path.ChangeExtension(document.Name, Extension(document.Format));

    public static string ContentType(DocumentFormat format) => format switch
    {
        DocumentFormat.Pdf => "application/pdf",
        DocumentFormat.Html => "text/html; charset=utf-8",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    private static string Extension(DocumentFormat format) => format switch
    {
        DocumentFormat.Pdf => ".pdf",
        DocumentFormat.Html => ".html",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };
}
