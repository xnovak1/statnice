using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>A chunk of text with its location, before it is embedded.</summary>
public sealed record ChunkDraft(string Text, ChunkLocation Location);
