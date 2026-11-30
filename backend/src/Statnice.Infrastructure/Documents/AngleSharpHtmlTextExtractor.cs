using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Ganss.Xss;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;

namespace Statnice.Infrastructure.Documents;

/// <summary>
/// HTML with HtmlSanitizer and AngleSharp. <see cref="Sanitize"/> cleans an upload (no scripts, event
/// handlers, <c>javascript:</c> links or other active content) and gives each block element (a heading, a
/// paragraph, a list item, …) that holds text a <c>data-anchor</c> attribute; the stored file is that
/// document in UTF-8. <see cref="Extract"/> walks the stored file the same way: the text of each block
/// element becomes a text block whose words carry the element's anchor.
/// </summary>
internal sealed class AngleSharpHtmlTextExtractor : IHtmlTextExtractor
{
    /// <summary>The attribute that marks the element a chunk's text comes from; the viewer looks it up.</summary>
    public const string AnchorAttribute = "data-anchor";

    private static readonly HashSet<string> Headings = ["H1", "H2", "H3", "H4", "H5", "H6"];

    /// <summary>Elements whose text is a block of its own, apart from the text around them.</summary>
    private static readonly HashSet<string> BlockElements =
    [
        "ADDRESS", "ARTICLE", "ASIDE", "BLOCKQUOTE", "BODY", "CAPTION", "DD", "DETAILS", "DIV", "DL", "DT",
        "FIELDSET", "FIGCAPTION", "FIGURE", "FOOTER", "FORM", "H1", "H2", "H3", "H4", "H5", "H6", "HEADER",
        "HR", "LEGEND", "LI", "MAIN", "NAV", "OL", "P", "PRE", "SECTION", "SUMMARY", "TABLE", "TBODY", "TD",
        "TFOOT", "TH", "THEAD", "TR", "UL",
    ];

    /// <summary>Elements whose content is not text a reader sees.</summary>
    private static readonly HashSet<string> Skipped = ["SCRIPT", "STYLE", "TEMPLATE", "NOSCRIPT", "SVG", "MATH"];

    public byte[] Sanitize(ReadOnlyMemory<byte> upload)
    {
        // Text has no NUL bytes; an HTML parser accepts anything, so this is what tells a binary file apart.
        if (upload.Span.IndexOf((byte)0) >= 0)
        {
            throw new UnreadableDocumentException("The file is not text, so not HTML.");
        }

        var parser = new HtmlParser();
        string decoded;
        using (var stream = new MemoryStream(upload.ToArray(), writable: false))
        {
            // Decodes by the BOM or <meta charset>, as a browser would.
            using var original = parser.ParseDocument(stream);
            decoded = original.DocumentElement.OuterHtml;
        }

        // Data attributes are not allowed, so an uploaded data-anchor cannot pass for one set here.
        using var document = parser.ParseDocument(new HtmlSanitizer().SanitizeDocument(decoded));
        AddAnchors(document);
        SetUtf8Charset(document);
        return Encoding.UTF8.GetBytes("<!DOCTYPE html>\n" + document.DocumentElement.OuterHtml);
    }

    public IReadOnlyList<TextBlock> Extract(ReadOnlyMemory<byte> stored)
    {
        using var document = new HtmlParser().ParseDocument(Encoding.UTF8.GetString(stored.Span));
        return ReadBlocks(document, element => element.GetAttribute(AnchorAttribute));
    }

    /// <summary>
    /// Gives each block element that holds text an <see cref="AnchorAttribute"/>, numbered in document order; an
    /// element with text both before and after a nested block keeps the one it got first.
    /// </summary>
    private static void AddAnchors(IDocument document)
    {
        var next = 1;
        ReadBlocks(document, element =>
        {
            if (element.GetAttribute(AnchorAttribute) is { } given)
            {
                return given;
            }

            var anchor = $"a{next++}";
            element.SetAttribute(AnchorAttribute, anchor);
            return anchor;
        });
    }

    /// <summary>The text blocks in document order, each with the anchor <paramref name="anchorOf"/> gives its element.</summary>
    private static List<TextBlock> ReadBlocks(IDocument document, Func<IElement, string?> anchorOf)
    {
        var blocks = new BlockCollector(anchorOf);
        if (document.Body is { } body)
        {
            blocks.Walk(body);
            blocks.Flush(body);
        }

        return blocks.Blocks;
    }

    /// <summary>The stored file is UTF-8 whatever the upload was in, so it says so.</summary>
    private static void SetUtf8Charset(IDocument document)
    {
        IElement? head = document.Head;
        if (head is null)
        {
            head = document.CreateElement("head");
            document.DocumentElement.Prepend(head);
        }

        foreach (var meta in head.QuerySelectorAll("meta[charset], meta[http-equiv]").ToList())
        {
            meta.Remove();
        }

        var charset = document.CreateElement("meta");
        charset.SetAttribute("charset", "utf-8");
        head.Prepend(charset);
    }

    /// <summary>Collects the text blocks in document order, with the anchor of the element each comes from.</summary>
    private sealed class BlockCollector(Func<IElement, string?> anchorOf)
    {
        private readonly StringBuilder _text = new();

        public List<TextBlock> Blocks { get; } = [];

        public void Walk(IElement element)
        {
            foreach (var child in element.ChildNodes)
            {
                switch (child)
                {
                    case IText text:
                        _text.Append(text.Data);
                        break;
                    case IElement { TagName: "BR" }:
                        _text.Append(' ');
                        break;
                    case IElement inner when Skipped.Contains(inner.TagName):
                        break;
                    case IElement inner when BlockElements.Contains(inner.TagName):
                        // Text before and after a nested block belongs to the enclosing element.
                        Flush(element);
                        Walk(inner);
                        Flush(inner);
                        break;
                    case IElement inner:
                        Walk(inner);
                        break;
                }
            }
        }

        /// <summary>Ends the block of text collected so far, if any, as text of <paramref name="element"/>.</summary>
        public void Flush(IElement element)
        {
            var words = _text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            _text.Clear();
            if (words.Length == 0)
            {
                return;
            }

            var anchor = anchorOf(element);
            var kind = Headings.Contains(element.TagName) ? TextBlockKind.Heading : TextBlockKind.Paragraph;
            Blocks.Add(new TextBlock(kind, [.. words.Select(w => new PositionedWord(w, Region: null, anchor))]));
        }
    }
}
