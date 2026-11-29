using Statnice.Application.Documents.Processing;

namespace Statnice.Application.Documents;

/// <summary>
/// Sanitizes an uploaded HTML file and extracts its text as headings and paragraphs. Each block of text
/// gets an anchor on the element it comes from, which its words carry, so a citation can find it.
/// </summary>
public interface IHtmlTextExtractor
{
    /// <returns>
    /// The sanitized file to store (UTF-8, no scripts, event handlers or other active content), and its text
    /// blocks; none when it has no text.
    /// </returns>
    /// <exception cref="UnreadableDocumentException">The file is not text, so not HTML.</exception>
    HtmlExtraction Extract(ReadOnlyMemory<byte> html);
}

/// <summary>The sanitized HTML file with anchors, and its text in reading order.</summary>
public sealed record HtmlExtraction(byte[] Html, IReadOnlyList<TextBlock> Blocks);
