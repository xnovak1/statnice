using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
using UglyToad.PdfPig.DocumentLayoutAnalysis.ReadingOrderDetector;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using PdfTextBlock = UglyToad.PdfPig.DocumentLayoutAnalysis.TextBlock;

namespace Statnice.Infrastructure.Documents;

/// <summary>
/// Extracts text with PdfPig: words with their boxes, grouped into blocks by page layout (Docstrum)
/// and put in reading order. A short block set noticeably larger than the body text is a heading.
/// </summary>
internal sealed class PdfPigTextExtractor : IPdfTextExtractor
{
    /// <summary>How much larger than the body text a block's font must be to count as a heading.</summary>
    private const double HeadingFontSizeRatio = 1.15;

    /// <summary>Longer blocks are paragraphs whatever their font size.</summary>
    private const int MaxHeadingLength = 200;

    private static ReadOnlySpan<byte> PdfHeader => "%PDF-"u8;

    public IReadOnlyList<TextBlock> Extract(ReadOnlyMemory<byte> pdf)
    {
        // PdfPig parses leniently; without the header the file is not a PDF at all.
        if (pdf.Span.IndexOf(PdfHeader) is < 0 or > 1024)
        {
            throw new UnreadableDocumentException("The file does not start with a PDF header.");
        }

        List<(Page Page, PdfTextBlock Block)> blocks;
        try
        {
            using var document = PdfDocument.Open(pdf.ToArray());
            blocks = [.. document.GetPages().SelectMany(page => BlocksInReadingOrder(page).Select(block => (page, block)))];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new UnreadableDocumentException("The file is not a readable PDF.", exception);
        }

        var bodyFontSize = BodyFontSize(blocks.Select(b => b.Block));
        return [.. blocks.SelectMany(b => SplitHeadings(b.Page, b.Block, bodyFontSize))];
    }

    /// <summary>
    /// Layout analysis often puts a heading in one block with the paragraph under it, so lines are
    /// classified one by one: consecutive heading-sized lines form a heading, the other lines a paragraph.
    /// </summary>
    private static IEnumerable<TextBlock> SplitHeadings(Page page, PdfTextBlock block, double bodyFontSize)
    {
        var runs = GroupAdjacentBy(block.TextLines, line => FontSize(line.Words) >= bodyFontSize * HeadingFontSizeRatio);
        foreach (var (isHeadingSize, lines) in runs)
        {
            var words = lines.SelectMany(line => line.Words).ToList();
            var isHeading = isHeadingSize && words.Sum(w => w.Text.Length + 1) <= MaxHeadingLength;
            yield return new TextBlock(
                isHeading ? TextBlockKind.Heading : TextBlockKind.Paragraph,
                [.. words.Select(word => new PositionedWord(word.Text, ToRegion(page, word)))]);
        }
    }

    private static IEnumerable<PdfTextBlock> BlocksInReadingOrder(Page page)
    {
        var words = page.GetWords(NearestNeighbourWordExtractor.Instance)
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .ToList();
        if (words.Count == 0)
        {
            return [];
        }

        var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
        return UnsupervisedReadingOrderDetector.Instance.Get(blocks);
    }

    /// <summary>PDF coordinates start at the bottom-left; regions start at the top-left like the screen.</summary>
    private static Region ToRegion(Page page, Word word)
    {
        var box = word.BoundingBox;
        return new Region(page.Number, box.Left, page.Height - box.Top, box.Width, box.Height);
    }

    /// <summary>The font size most of the text is set in, weighted by letters.</summary>
    private static double BodyFontSize(IEnumerable<PdfTextBlock> blocks) =>
        blocks.SelectMany(b => b.TextLines).SelectMany(l => l.Words).SelectMany(w => w.Letters)
            .GroupBy(letter => Math.Round(letter.PointSize, 1))
            .OrderByDescending(size => size.Count())
            .Select(size => size.Key)
            .FirstOrDefault();

    private static double FontSize(IEnumerable<Word> words) =>
        words.SelectMany(w => w.Letters).Select(letter => letter.PointSize).DefaultIfEmpty(0).Average();

    /// <summary>Groups consecutive items with the same key, keeping their order.</summary>
    private static List<(TKey Key, List<T> Items)> GroupAdjacentBy<T, TKey>(IEnumerable<T> source, Func<T, TKey> key)
    {
        var groups = new List<(TKey Key, List<T> Items)>();
        foreach (var item in source)
        {
            var itemKey = key(item);
            if (groups.Count > 0 && EqualityComparer<TKey>.Default.Equals(groups[^1].Key, itemKey))
            {
                groups[^1].Items.Add(item);
            }
            else
            {
                groups.Add((itemKey, [item]));
            }
        }

        return groups;
    }
}
