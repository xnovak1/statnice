using Statnice.Application.Documents.Processing;

namespace Statnice.Application.Documents;

/// <summary>
/// HTML documents: an upload is sanitized into the file that is stored, with an anchor on each element that
/// holds a block of text; the stored file's text is extracted as headings and paragraphs whose words carry
/// those anchors, so a citation can find its elements. Upload and re-indexing extract the same anchors.
/// </summary>
public interface IHtmlTextExtractor
{
    /// <returns>The file to store: UTF-8, no scripts, event handlers or other active content, and anchored.</returns>
    /// <exception cref="UnreadableDocumentException">The file is not text, so not HTML.</exception>
    byte[] Sanitize(ReadOnlyMemory<byte> upload);

    /// <param name="stored">A file made by <see cref="Sanitize"/>.</param>
    /// <returns>The text blocks in reading order; none when the file has no text.</returns>
    IReadOnlyList<TextBlock> Extract(ReadOnlyMemory<byte> stored);
}
