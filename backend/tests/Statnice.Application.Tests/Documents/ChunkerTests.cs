using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;

namespace Statnice.Application.Tests.Documents;

/// <summary>
/// Worked examples for the chunker. Unless a test says otherwise, every word counts as one token,
/// so the expected chunks can be worked out by hand.
/// </summary>
public sealed class ChunkerTests
{
    [Fact]
    public void Packs_whole_paragraphs_into_a_chunk_until_the_next_one_would_exceed_the_length()
    {
        var chunks = Split([Paragraph("a b"), Paragraph("c d"), Paragraph("e f")], length: 5, overlap: 0);

        Assert.Equal(["a b\n\nc d", "e f"], Texts(chunks));
    }

    [Fact]
    public void A_heading_starts_a_new_chunk_that_records_the_heading()
    {
        var chunks = Split(
            [Paragraph("a b"), Heading("Intro"), Paragraph("c d"), Heading("Next part"), Paragraph("e")],
            length: 100, overlap: 0);

        Assert.Equal(["a b", "Intro\n\nc d", "Next part\n\ne"], Texts(chunks));
        Assert.Equal([null, "Intro", "Next part"], chunks.Select(c => c.Location.Heading));
    }

    [Fact]
    public void A_paragraph_longer_than_the_length_is_split_into_overlapping_chunks()
    {
        var chunks = Split([Paragraph("w1 w2 w3 w4 w5 w6 w7 w8")], length: 4, overlap: 2);

        Assert.Equal(["w1 w2 w3 w4", "w3 w4 w5 w6", "w5 w6 w7 w8"], Texts(chunks));
    }

    [Fact]
    public void The_overlap_carries_the_end_of_the_previous_paragraph_with_its_paragraph_break()
    {
        var chunks = Split([Paragraph("a b c"), Paragraph("d e f")], length: 4, overlap: 1);

        Assert.Equal(["a b c", "c\n\nd e f"], Texts(chunks));
    }

    [Fact]
    public void A_new_section_does_not_repeat_the_end_of_the_previous_section()
    {
        var chunks = Split([Paragraph("a b c"), Heading("H"), Paragraph("d")], length: 4, overlap: 2);

        Assert.Equal(["a b c", "H\n\nd"], Texts(chunks));
    }

    [Fact]
    public void Lengths_and_overlap_are_measured_in_tokens_not_words()
    {
        // "long" is 3 tokens, every other word 1. "a long b" is 5 tokens; the overlap of at most 3 tokens
        // can only hold "b" ("long b" is 4). "b c long" is 5; its overlap is "long" (3), followed by "d".
        var counter = new TokensPerWord(new Dictionary<string, int> { ["long"] = 3 });

        var chunks = Split([Paragraph("a long b c long d")], length: 5, overlap: 3, counter);

        Assert.Equal(["a long b", "b c long", "long d"], Texts(chunks));
        Assert.All(chunks, c => Assert.True(c.Text.Split(' ', '\n').Where(w => w.Length > 0).Sum(counter.CountTokens) <= 5));
    }

    [Fact]
    public void The_overlap_gives_way_to_a_word_that_would_not_fit_next_to_it()
    {
        // "big" is 3 tokens: next to any of the 2-token overlap "a b" it would exceed the length of 3.
        var counter = new TokensPerWord(new Dictionary<string, int> { ["big"] = 3 });

        var chunks = Split([Paragraph("a b big")], length: 3, overlap: 2, counter);

        Assert.Equal(["a b", "big"], Texts(chunks));
    }

    [Fact]
    public void No_text_gives_no_chunks()
    {
        Assert.Empty(Split([], length: 10, overlap: 2));
    }

    [Fact]
    public void Each_chunk_keeps_its_start_page_and_one_region_per_line_of_its_words()
    {
        var paragraph = new TextBlock(TextBlockKind.Paragraph,
        [
            new PositionedWord("a", new Region(1, X: 10, Y: 100, Width: 10, Height: 12)),
            new PositionedWord("b", new Region(1, X: 25, Y: 100, Width: 10, Height: 12)),
            new PositionedWord("c", new Region(1, X: 10, Y: 120, Width: 10, Height: 12)),
            new PositionedWord("d", new Region(2, X: 10, Y: 50, Width: 15, Height: 12)),
        ]);

        var chunks = Split([paragraph], length: 3, overlap: 0);

        Assert.Equal(
            new ChunkLocation(1, null, [new Region(1, 10, 100, 25, 12), new Region(1, 10, 120, 10, 12)]),
            chunks[0].Location,
            LocationComparer.Instance);
        Assert.Equal(
            new ChunkLocation(2, null, [new Region(2, 10, 50, 15, 12)]),
            chunks[1].Location,
            LocationComparer.Instance);
    }

    private static IReadOnlyList<ChunkDraft> Split(
        IReadOnlyList<TextBlock> blocks, int length, int overlap, ITokenCounter? counter = null) =>
        new Chunker(counter ?? new OneTokenPerWord()).Split(blocks, new ChunkingSettings(length, overlap));

    private static string[] Texts(IReadOnlyList<ChunkDraft> chunks) => [.. chunks.Select(c => c.Text)];

    private static TextBlock Paragraph(string text) => Block(TextBlockKind.Paragraph, text);

    private static TextBlock Heading(string text) => Block(TextBlockKind.Heading, text);

    private static TextBlock Block(TextBlockKind kind, string text) =>
        new(kind, [.. text.Split(' ').Select(w => new PositionedWord(w, Region: null))]);

    private sealed class OneTokenPerWord : ITokenCounter
    {
        public int CountTokens(string text) => 1;
    }

    /// <summary>Records compare lists by reference; compare locations by their regions' values.</summary>
    private sealed class LocationComparer : IEqualityComparer<ChunkLocation>
    {
        public static readonly LocationComparer Instance = new();

        public bool Equals(ChunkLocation? x, ChunkLocation? y) =>
            x is not null && y is not null && x.Page == y.Page && x.Heading == y.Heading && x.Regions.SequenceEqual(y.Regions);

        public int GetHashCode(ChunkLocation obj) => HashCode.Combine(obj.Page, obj.Heading);
    }

    private sealed class TokensPerWord(Dictionary<string, int> tokens) : ITokenCounter
    {
        public int CountTokens(string text) => tokens.GetValueOrDefault(text, 1);
    }
}
