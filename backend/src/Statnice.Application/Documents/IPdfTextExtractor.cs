using Statnice.Application.Documents.Processing;

namespace Statnice.Application.Documents;

/// <summary>Extracts a PDF's text as headings and paragraphs of positioned words, in reading order.</summary>
public interface IPdfTextExtractor
{
    /// <returns>The text blocks; none when the PDF has no extractable text, such as a scan.</returns>
    /// <exception cref="UnreadableDocumentException">The file is not a PDF that can be read.</exception>
    IReadOnlyList<TextBlock> Extract(ReadOnlyMemory<byte> pdf);
}

/// <summary>The uploaded file is not a valid document of its format.</summary>
public sealed class UnreadableDocumentException(string message, Exception? innerException = null)
    : Exception(message, innerException);
