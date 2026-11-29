using Statnice.Domain.Documents;

namespace Statnice.Application.Chat;

/// <summary>
/// What an answer's <c>[n]</c> points to: passage <see cref="Number"/> of the prompt, in the document it
/// comes from at the place the chunk covers (F4, ADR-0003). <see cref="DocumentFormat"/> is the format of the
/// document's stored file.
/// </summary>
public sealed record Citation(
    int Number, Guid DocumentId, string DocumentName, DocumentFormat DocumentFormat, ChunkLocation Location);
