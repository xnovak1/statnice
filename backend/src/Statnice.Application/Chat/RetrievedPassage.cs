using Statnice.Domain.Documents;

namespace Statnice.Application.Chat;

/// <summary>
/// A chunk found for a question, with the name of the document it comes from and the format of its stored
/// file, which decides how a citation opens it (F4).
/// </summary>
public sealed record RetrievedPassage(Chunk Chunk, string DocumentName, DocumentFormat DocumentFormat);
