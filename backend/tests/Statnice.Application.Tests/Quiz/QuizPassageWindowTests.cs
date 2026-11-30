using Statnice.Application.Quiz;

namespace Statnice.Application.Tests.Quiz;

/// <summary>
/// A quiz question is built from a random chunk and its neighbours: a run of consecutive chunks of the same
/// document that contains the picked one. Where the run starts around it is random too.
/// </summary>
public sealed class QuizPassageWindowTests
{
    private static readonly Guid Document = Guid.NewGuid();

    [Theory]
    [InlineData(5, 10, Pick.Lowest, 3)]
    [InlineData(5, 10, Pick.Highest, 5)]
    [InlineData(0, 10, Pick.Lowest, 0)]
    [InlineData(0, 10, Pick.Highest, 0)]
    [InlineData(9, 10, Pick.Lowest, 7)]
    [InlineData(9, 10, Pick.Highest, 7)]
    public void The_run_of_three_contains_the_picked_chunk_and_stays_inside_the_document(
        int pickedIndex, int chunkCount, Pick pick, int expectedStart)
    {
        var window = QuizPassageWindow.Around(new QuizAnchor(Document, pickedIndex, chunkCount), 3, new FixedRandom(pick));

        Assert.Equal(new QuizPassageWindow(Document, expectedStart, 3), window);
    }

    [Theory]
    [InlineData(Pick.Lowest)]
    [InlineData(Pick.Highest)]
    public void A_document_shorter_than_the_run_gives_all_its_chunks(Pick pick)
    {
        var window = QuizPassageWindow.Around(new QuizAnchor(Document, 1, 2), 3, new FixedRandom(pick));

        Assert.Equal(new QuizPassageWindow(Document, 0, 2), window);
    }

    [Fact]
    public void A_run_of_one_is_just_the_picked_chunk()
    {
        var window = QuizPassageWindow.Around(new QuizAnchor(Document, 4, 10), 1, new FixedRandom(Pick.Highest));

        Assert.Equal(new QuizPassageWindow(Document, 4, 1), window);
    }

    public enum Pick
    {
        Lowest,
        Highest,
    }

    /// <summary>Always picks the lowest or the highest value it is allowed to.</summary>
    private sealed class FixedRandom(Pick pick) : Random
    {
        public override int Next(int minValue, int maxValue) => pick == Pick.Lowest ? minValue : maxValue - 1;
    }
}
