using Statnice.Application.Chat;
using Statnice.Domain.Documents;

namespace Statnice.Application.Tests.Chat;

/// <summary>
/// The answer streams through the filter, which keeps only citations of the numbered passages that were in
/// the prompt (ADR-0003) and maps them to where the passages are.
/// </summary>
public sealed class CitationFilterTests
{
    private static readonly RetrievedPassage Matrices = Passage("Algebra.pdf", page: 3);
    private static readonly RetrievedPassage Graphs = Passage("Grafy.pdf", page: 7);

    [Fact]
    public void A_valid_citation_stays_in_the_text_and_maps_to_its_passage()
    {
        var filter = new CitationFilter([Matrices, Graphs]);

        var text = Stream(filter, "A matrix is an array [1].");

        Assert.Equal("A matrix is an array [1].", text);
        var citation = Assert.Single(filter.Citations);
        Assert.Equal(1, citation.Number);
        Assert.Equal(Matrices.Chunk.DocumentId, citation.DocumentId);
        Assert.Equal("Algebra.pdf", citation.DocumentName);
        Assert.Equal(Matrices.Chunk.Location, citation.Location);
    }

    [Fact]
    public void Citations_are_listed_once_each_in_the_order_they_are_first_cited()
    {
        var filter = new CitationFilter([Matrices, Graphs]);

        var text = Stream(filter, "Graphs [2] and matrices [1][2], see [1, 1, 2].");

        Assert.Equal("Graphs [2] and matrices [1][2], see [1, 2].", text);
        Assert.Equal([2, 1], filter.Citations.Select(c => c.Number));
    }

    [Theory]
    [InlineData("Wrong [3].", "Wrong .")]
    [InlineData("Zero [0].", "Zero .")]
    [InlineData("Mixed [1, 3].", "Mixed [1].")]
    [InlineData("Huge [99999999999999999999].", "Huge .")]
    public void Numbers_that_were_not_in_the_prompt_are_dropped(string answer, string expected)
    {
        var filter = new CitationFilter([Matrices, Graphs]);

        Assert.Equal(expected, Stream(filter, answer));
        Assert.All(filter.Citations, c => Assert.InRange(c.Number, 1, 2));
    }

    [Theory]
    [InlineData("An interval [a, b] here.")]
    [InlineData("Empty [] brackets.")]
    [InlineData("Unclosed [1 at the end")]
    [InlineData("Trailing comma [1,] here.")]
    [InlineData("Nested [[x]] brackets.")]
    [InlineData("A lone [")]
    public void Brackets_that_are_not_citations_are_left_as_text(string answer)
    {
        var filter = new CitationFilter([Matrices, Graphs]);

        Assert.Equal(answer, Stream(filter, answer));
        Assert.Empty(filter.Citations);
    }

    [Fact]
    public void A_citation_split_across_deltas_is_held_back_until_it_is_complete()
    {
        var filter = new CitationFilter([Matrices]);

        Assert.Equal("Matrices ", filter.Push("Matrices ["));
        Assert.Equal(string.Empty, filter.Push("1"));
        Assert.Equal("[1] work.", filter.Push("] work."));
        Assert.Equal("Wrong ", filter.Push("Wrong ["));
        Assert.Equal(string.Empty, filter.Push("2"));
        Assert.Equal(".", filter.Push("]."));
        Assert.Equal(string.Empty, filter.Flush());
    }

    [Fact]
    public void Held_back_text_that_never_became_a_citation_is_released()
    {
        var filter = new CitationFilter([Matrices]);

        Assert.Equal("Done ", filter.Push("Done [1"));
        Assert.Equal("[1", filter.Flush());
    }

    [Fact]
    public void A_long_bracket_run_is_released_instead_of_held_back_forever()
    {
        var filter = new CitationFilter([Matrices]);
        var digits = new string('1', 100);

        Assert.Equal($"x [{digits}", filter.Push($"x [{digits}"));
    }

    private static string Stream(CitationFilter filter, string answer)
    {
        // One character per delta, the hardest split for the filter.
        var text = string.Concat(answer.Select(c => filter.Push(c.ToString())));
        return text + filter.Flush();
    }

    private static RetrievedPassage Passage(string documentName, int page)
    {
        var location = new ChunkLocation(page, "Heading", [new Region(page, 72, 100, 200, 12)]);
        var chunk = new Chunk(Guid.CreateVersion7(), 0, $"Text of {documentName}", location, new float[Chunk.EmbeddingDimension]);
        return new RetrievedPassage(chunk, documentName, DocumentFormat.Pdf);
    }
}
