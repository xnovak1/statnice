using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>Where a document's file is stored and how it is served.</summary>
public static class DocumentFiles
{
    public static string StorageKey(Document document) => $"documents/{document.Id:N}{Extension(document.Format)}";

    public static string ContentType(DocumentFormat format) => format switch
    {
        DocumentFormat.Pdf => "application/pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    private static string Extension(DocumentFormat format) => format switch
    {
        DocumentFormat.Pdf => ".pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };
}
