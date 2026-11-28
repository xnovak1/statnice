namespace Statnice.Application.Documents.Processing;

/// <param name="Length">The most tokens a chunk may have.</param>
/// <param name="Overlap">How many tokens from the end of a chunk the next chunk repeats.</param>
public sealed record ChunkingSettings(int Length, int Overlap);
