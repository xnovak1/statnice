using Statnice.Application.Chat;

namespace Statnice.Application.Quiz;

/// <summary>Where quiz questions come from: the chunks of the ready documents (L1).</summary>
public interface IQuizPassages
{
    /// <summary>
    /// A chunk of a ready document picked at random, of the topic's documents when <paramref name="topicId"/> is
    /// given, or <c>null</c> when there is none. A chunk of <paramref name="avoid"/> is picked only when every
    /// matching chunk is among them.
    /// </summary>
    Task<QuizAnchor?> PickRandomAsync(Guid? topicId, IReadOnlyCollection<Guid> avoid, CancellationToken cancellationToken);

    /// <summary>The chunks of the window, in document order; fewer when the document has changed meanwhile.</summary>
    Task<IReadOnlyList<RetrievedPassage>> InWindowAsync(QuizPassageWindow window, CancellationToken cancellationToken);

    /// <summary>The chunks with these ids that still exist, in no particular order.</summary>
    Task<IReadOnlyList<RetrievedPassage>> FindAsync(IReadOnlyCollection<Guid> chunkIds, CancellationToken cancellationToken);
}

/// <summary>A chunk picked for a quiz question: its document, its <see cref="Index"/> there, and how many chunks the document has.</summary>
public sealed record QuizAnchor(Guid DocumentId, int Index, int ChunkCount);
