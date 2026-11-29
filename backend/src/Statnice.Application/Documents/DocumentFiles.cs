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

    public static string StorageKey(Document document) => $"documents/{document.Id:N}{Extension(document.Format)}";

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
