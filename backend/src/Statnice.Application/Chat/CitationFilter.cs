using System.Globalization;
using System.Text;

namespace Statnice.Application.Chat;

/// <summary>
/// Passes a streamed answer through, keeping only citations of the numbered passages that were in the
/// prompt (ADR-0003). A marker is <c>[n]</c> or <c>[n, m, …]</c>; numbers outside <c>1…passages</c> are
/// removed from the text, so they never reach the client, and repeats inside one marker are merged. Any
/// other bracketed text, such as an interval <c>[a, b]</c>, is left alone. A marker split across deltas is
/// held back until it is complete.
/// </summary>
public sealed class CitationFilter(IReadOnlyList<RetrievedPassage> passages)
{
    /// <summary>Longer bracket runs are not citations; they are released rather than held back.</summary>
    private const int MaxMarkerLength = 32;

    private readonly StringBuilder _pending = new();
    private readonly List<Citation> _citations = [];

    /// <summary>The cited passages, each once, in the order they were first cited.</summary>
    public IReadOnlyList<Citation> Citations => _citations;

    /// <summary>Takes the next piece of the answer and returns the text that can be sent on now.</summary>
    public string Push(string delta)
    {
        var output = new StringBuilder();
        foreach (var c in delta)
        {
            Accept(c, output);
        }

        return output.ToString();
    }

    /// <summary>Releases whatever is still held back, at the end of the answer.</summary>
    public string Flush()
    {
        var rest = _pending.ToString();
        _pending.Clear();
        return rest;
    }

    private void Accept(char c, StringBuilder output)
    {
        if (_pending.Length == 0)
        {
            if (c == '[')
            {
                _pending.Append(c);
            }
            else
            {
                output.Append(c);
            }

            return;
        }

        if (c == ']')
        {
            _pending.Append(c);
            output.Append(Resolve(_pending.ToString()));
            _pending.Clear();
            return;
        }

        if ((char.IsAsciiDigit(c) || c is ',' or ' ') && _pending.Length < MaxMarkerLength)
        {
            _pending.Append(c);
            return;
        }

        // Not a citation after all: release what was held back and look at this character afresh,
        // since it may open a marker itself.
        output.Append(Flush());
        Accept(c, output);
    }

    /// <summary>The text to emit for a complete bracket run <c>[…]</c>.</summary>
    private string Resolve(string marker)
    {
        var parts = marker[1..^1].Split(',', StringSplitOptions.TrimEntries);
        if (parts.Any(p => p.Length == 0 || !p.All(char.IsAsciiDigit)))
        {
            return marker;
        }

        var kept = parts
            .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Where(n => n >= 1 && n <= passages.Count)
            .Distinct()
            .ToList();
        foreach (var number in kept)
        {
            Cite(number);
        }

        return kept.Count == 0 ? string.Empty : $"[{string.Join(", ", kept)}]";
    }

    private void Cite(int number)
    {
        if (_citations.Any(c => c.Number == number))
        {
            return;
        }

        var passage = passages[number - 1];
        _citations.Add(new Citation(
            number, passage.Chunk.DocumentId, passage.DocumentName, passage.DocumentFormat, passage.Chunk.Location));
    }
}
