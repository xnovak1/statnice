namespace Statnice.Application.Quiz;

/// <summary>
/// The passages of a quiz question: <see cref="Count"/> consecutive chunks of one document from index
/// <see cref="Start"/> (L1).
/// </summary>
public sealed record QuizPassageWindow(Guid DocumentId, int Start, int Count)
{
    /// <summary>
    /// A run of up to <paramref name="size"/> consecutive chunks that contains the picked chunk and stays inside its
    /// document; <paramref name="random"/> decides where around the picked chunk it starts, so the same chunk can
    /// lead to different questions.
    /// </summary>
    public static QuizPassageWindow Around(QuizAnchor anchor, int size, Random random)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);

        var count = Math.Min(size, anchor.ChunkCount);
        var lowest = Math.Max(0, anchor.Index - count + 1);
        var highest = Math.Min(anchor.Index, anchor.ChunkCount - count);
        return new QuizPassageWindow(anchor.DocumentId, random.Next(lowest, highest + 1), count);
    }
}
