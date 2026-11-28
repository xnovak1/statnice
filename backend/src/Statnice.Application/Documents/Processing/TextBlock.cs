using Statnice.Domain.Documents;

namespace Statnice.Application.Documents.Processing;

/// <summary>A heading or paragraph of extracted text, as words in reading order.</summary>
public sealed record TextBlock(TextBlockKind Kind, IReadOnlyList<PositionedWord> Words);

public enum TextBlockKind
{
    Paragraph,
    Heading,
}

/// <summary>A word and where it is on the page, if the format has positions.</summary>
public sealed record PositionedWord(string Text, Region? Region);
