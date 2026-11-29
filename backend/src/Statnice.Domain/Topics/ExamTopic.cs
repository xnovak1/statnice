namespace Statnice.Domain.Topics;

/// <summary>
/// A státnice exam topic (F6). Documents belong to zero or more topics; there is no other hierarchy.
/// Names are unique, compared without regard to case.
/// </summary>
public sealed class ExamTopic
{
    public const int MaxNameLength = 200;

    private ExamTopic(Guid id, string name)
    {
        Id = id;
        Name = name;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public static ExamTopic Create(string name) => new(Guid.CreateVersion7(), CheckedName(name));

    public void Rename(string name) => Name = CheckedName(name);

    /// <summary>A name as it is stored: trimmed, with runs of white space collapsed to one space.</summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string CheckedName(string name)
    {
        var normalized = NormalizeName(name);
        ArgumentException.ThrowIfNullOrEmpty(normalized, nameof(name));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(normalized.Length, MaxNameLength, nameof(name));
        return normalized;
    }
}
