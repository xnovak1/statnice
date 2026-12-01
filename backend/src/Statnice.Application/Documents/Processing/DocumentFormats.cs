using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// What processing does differently for each file format, in one place: how an uploaded original becomes the
/// canonical file that is stored and served, why an unreadable original fails, and how the text of a stored file is
/// extracted. A new format needs a branch in each, besides its extension in the upload.
/// </summary>
public sealed class DocumentFormats(
    IPdfTextExtractor pdfTextExtractor, IHtmlTextExtractor htmlTextExtractor, IPdfConverter pdfConverter)
{
    /// <summary>
    /// The canonical file of an uploaded original: a Word file converted to PDF, an HTML file sanitized (so what
    /// visitors open or download has no active content), a PDF as it is.
    /// </summary>
    /// <exception cref="UnreadableDocumentException">The original is not a valid file of its format.</exception>
    /// <exception cref="PdfConversionException">The converter failed or could not be reached; it may pass.</exception>
    public async Task<byte[]> ToCanonicalAsync(Document document, byte[] original, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.OriginalFormat switch
        {
            DocumentFormat.Word => await pdfConverter.ConvertAsync(original, document.Name, cancellationToken),
            DocumentFormat.Html => htmlTextExtractor.Sanitize(original),
            _ => original,
        };
    }

    /// <summary>Why a document fails whose original, in <paramref name="originalFormat"/>, cannot be read.</summary>
    public static DocumentFailure Unreadable(DocumentFormat originalFormat) => originalFormat switch
    {
        DocumentFormat.Word => DocumentFailure.InvalidWord,
        DocumentFormat.Html => DocumentFailure.InvalidHtml,
        _ => DocumentFailure.InvalidPdf,
    };

    /// <summary>The text of a stored (canonical) file, in the stored format.</summary>
    /// <exception cref="UnreadableDocumentException">The file is not a valid file of its format.</exception>
    public IReadOnlyList<TextBlock> Extract(DocumentFormat storedFormat, ReadOnlyMemory<byte> content) => storedFormat switch
    {
        DocumentFormat.Pdf => pdfTextExtractor.Extract(content),
        DocumentFormat.Html => htmlTextExtractor.Extract(content),
        _ => throw new ArgumentOutOfRangeException(nameof(storedFormat), storedFormat, "Files of this format are not stored."),
    };
}
