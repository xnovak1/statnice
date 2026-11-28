namespace Statnice.Domain.Documents;

/// <summary>Where a chunk is in its document, so a citation can open it at that place (F4).</summary>
/// <param name="Page">The 1-based page the chunk starts on; <c>null</c> for formats without pages.</param>
/// <param name="Heading">The heading of the section the chunk belongs to, if any.</param>
/// <param name="Regions">The rectangles covering the chunk's text, one per line, in reading order.</param>
public sealed record ChunkLocation(int? Page, string? Heading, IReadOnlyList<Region> Regions);
