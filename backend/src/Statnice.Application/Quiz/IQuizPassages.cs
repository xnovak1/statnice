using Statnice.Application.Chat;

namespace Statnice.Application.Quiz;

/// <summary>Where quiz questions come from: the chunks of the ready documents (L1).</summary>
public interface IQuizPassages
{
    /// <summary>A chunk of a ready document picked at random, or <c>null</c> when there is none.</summary>
    Task<QuizAnchor?> PickRandomAsync(CancellationToken cancellationToken);

    /// <summary>The chunks of the window, in document order; fewer when the document has changed meanwhile.</summary>
    Task<IReadOnlyList<RetrievedPassage>> InWindowAsync(QuizPassageWindow window, CancellationToken cancellationToken);

    /// <summary>The chunks with these ids that still exist, in no particular order.</summary>
    Task<IReadOnlyList<RetrievedPassage>> FindAsync(IReadOnlyCollection<Guid> chunkIds, CancellationToken cancellationToken);
}

/// <summary>A chunk picked for a quiz question: its document, its <see cref="Index"/> there, and how many chunks the document has.</summary>
public sealed record QuizAnchor(Guid DocumentId, int Index, int ChunkCount);
