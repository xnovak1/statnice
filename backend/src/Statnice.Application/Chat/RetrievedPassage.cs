using Statnice.Domain.Documents;

namespace Statnice.Application.Chat;

/// <summary>A chunk found for a question, with the name of the document it comes from.</summary>
public sealed record RetrievedPassage(Chunk Chunk, string DocumentName);
