using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// Splits extracted text into token-bounded chunks. A heading always starts a new chunk, and no
/// chunk crosses into the next section. Within a section whole paragraphs are packed into a chunk
/// while they fit; a paragraph that does not fit moves to the next chunk, and one longer than the
/// chunk length is split between words. Each chunk after the first in a section starts by repeating
/// the last <see cref="ChunkingSettings.Overlap"/> tokens of the previous chunk.
/// </summary>
public sealed class Chunker(ITokenCounter tokenCounter)
{
    public IReadOnlyList<ChunkDraft> Split(IReadOnlyList<TextBlock> blocks, ChunkingSettings settings)
    {
        var chunks = new List<ChunkDraft>();
        var current = new ChunkBuffer();
        string? heading = null;

        for (var blockIndex = 0; blockIndex < blocks.Count; blockIndex++)
        {
            var block = blocks[blockIndex];
            var words = block.Words.Select(w => new Entry(w, blockIndex, tokenCounter.CountTokens(w.Text))).ToList();

            if (block.Kind == TextBlockKind.Heading)
            {
                Emit();
                current.Clear();
                heading = string.Join(' ', block.Words.Select(w => w.Text));
            }

            // Move a paragraph that does not fit to the next chunk whole, rather than splitting it.
            if (current.HasFreshWords && current.Tokens + words.Sum(w => w.Tokens) > settings.Length)
            {
                EmitAndKeepOverlap();
            }

            foreach (var word in words)
            {
                if (current.Tokens + word.Tokens > settings.Length)
                {
                    if (current.HasFreshWords)
                    {
                        EmitAndKeepOverlap();
                    }

                    // The overlap gives way to a word that would not fit next to it.
                    while (current.Count > 0 && current.Tokens + word.Tokens > settings.Length)
                    {
                        current.RemoveFirst();
                    }
                }

                current.Add(word);
            }
        }

        Emit();
        return chunks;

        void Emit()
        {
            if (current.HasFreshWords)
            {
                chunks.Add(current.ToDraft(heading));
            }
        }

        void EmitAndKeepOverlap()
        {
            Emit();
            current.KeepTail(settings.Overlap);
        }
    }

    private sealed record Entry(PositionedWord Word, int BlockIndex, int Tokens);

    /// <summary>The words of the chunk being built; the overlap carried over from the previous chunk is not fresh.</summary>
    private sealed class ChunkBuffer
    {
        private readonly List<Entry> _entries = [];
        private int _freshCount;

        public int Count => _entries.Count;

        public int Tokens { get; private set; }

        public bool HasFreshWords => _freshCount > 0;

        public void Add(Entry entry)
        {
            _entries.Add(entry);
            Tokens += entry.Tokens;
            _freshCount++;
        }

        public void RemoveFirst()
        {
            Tokens -= _entries[0].Tokens;
            _entries.RemoveAt(0);
            _freshCount = Math.Min(_freshCount, _entries.Count);
        }

        public void Clear()
        {
            _entries.Clear();
            Tokens = 0;
            _freshCount = 0;
        }

        /// <summary>Keeps only the last words that fit in <paramref name="overlapTokens"/>, as the start of the next chunk.</summary>
        public void KeepTail(int overlapTokens)
        {
            var kept = 0;
            var tokens = 0;
            while (kept < _entries.Count && tokens + _entries[^(kept + 1)].Tokens <= overlapTokens)
            {
                tokens += _entries[^(kept + 1)].Tokens;
                kept++;
            }

            _entries.RemoveRange(0, _entries.Count - kept);
            Tokens = tokens;
            _freshCount = 0;
        }

        public ChunkDraft ToDraft(string? heading)
        {
            var text = string.Join(
                "\n\n",
                _entries.GroupAdjacent(e => e.BlockIndex).Select(block => string.Join(' ', block.Select(e => e.Word.Text))));
            var regions = MergeLines(_entries.Select(e => e.Word.Region).OfType<Region>());
            var anchors = _entries.Select(e => e.Word.Anchor).OfType<string>().Distinct().ToList();
            return new ChunkDraft(text, new ChunkLocation(regions.FirstOrDefault()?.Page, heading, regions, anchors));
        }

        /// <summary>Joins the boxes of consecutive words on the same line into one box per line.</summary>
        private static List<Region> MergeLines(IEnumerable<Region> words)
        {
            var lines = new List<Region>();
            foreach (var word in words)
            {
                if (lines.Count > 0 && IsSameLine(lines[^1], word))
                {
                    lines[^1] = Union(lines[^1], word);
                }
                else
                {
                    lines.Add(word);
                }
            }

            return lines;
        }

        /// <summary>The same page, vertically overlapping by more than half the shorter height, and further right.</summary>
        private static bool IsSameLine(Region line, Region word)
        {
            if (line.Page != word.Page || word.X < line.X)
            {
                return false;
            }

            var overlap = Math.Min(line.Y + line.Height, word.Y + word.Height) - Math.Max(line.Y, word.Y);
            return overlap > Math.Min(line.Height, word.Height) / 2;
        }

        private static Region Union(Region a, Region b)
        {
            var x = Math.Min(a.X, b.X);
            var y = Math.Min(a.Y, b.Y);
            return new Region(
                a.Page, x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
        }
    }
}

internal static class EnumerableExtensions
{
    /// <summary>Groups consecutive elements with the same key.</summary>
    public static IEnumerable<List<T>> GroupAdjacent<T, TKey>(this IEnumerable<T> source, Func<T, TKey> key)
    {
        List<T>? group = null;
        foreach (var item in source)
        {
            if (group is not null && !EqualityComparer<TKey>.Default.Equals(key(group[0]), key(item)))
            {
                yield return group;
                group = null;
            }

            (group ??= []).Add(item);
        }

        if (group is not null)
        {
            yield return group;
        }
    }
}
