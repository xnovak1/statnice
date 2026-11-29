using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>A document as the admin sees it: with whether it is outdated and should be re-indexed (ADR-0002).</summary>
public sealed record AdminDocument(Document Document, bool IsOutdated);
