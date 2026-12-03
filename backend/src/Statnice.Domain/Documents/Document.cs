using Statnice.Domain.Topics;

namespace Statnice.Domain.Documents;

/// <summary>
/// An uploaded coursework document. It is created as <see cref="DocumentStatus.Processing"/>, with a processing
/// job that the background worker runs (L3), and ends either <see cref="DocumentStatus.Ready"/> (its chunks are searchable) or
/// <see cref="DocumentStatus.Failed"/> with the reason. It belongs to zero or more exam topics (F6).
/// </summary>
public sealed class Document
{
    private readonly List<ExamTopic> _topics = [];

    private Document(
        Guid id, string name, DocumentFormat originalFormat, DocumentFormat format, long sizeBytes, DateTimeOffset uploadedAt)
    {
        Id = id;
        Name = name;
        OriginalFormat = originalFormat;
        Format = format;
        SizeBytes = sizeBytes;
        UploadedAt = uploadedAt;
        Status = DocumentStatus.Processing;
    }

    public Guid Id { get; private set; }

    /// <summary>The uploaded file's name, shown to users and used for downloads.</summary>
    public string Name { get; private set; }

    /// <summary>The format the file was uploaded in.</summary>
    public DocumentFormat OriginalFormat { get; private set; }

    /// <summary>
    /// The format of the stored file, which chunks point into and visitors download: Word files are
    /// converted to PDF while processing and only the PDF is kept.
    /// </summary>
    public DocumentFormat Format { get; private set; }

    /// <summary>
    /// The size of the stored file; until processing has stored it (converted or sanitized), the uploaded file's size.
    /// </summary>
    public long SizeBytes { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    public DocumentStatus Status { get; private set; }

    /// <summary>Why processing failed, when <see cref="Status"/> is <see cref="DocumentStatus.Failed"/>.</summary>
    public DocumentFailure? Failure { get; private set; }

    /// <summary>The settings the chunks were made with (ADR-0002), once the document is ready.</summary>
    public ProcessingSettings? ProcessedWith { get; private set; }

    /// <summary>The exam topics the document belongs to; there may be none.</summary>
    public IReadOnlyCollection<ExamTopic> Topics => _topics;

    /// <summary>A newly uploaded document; a Word file is stored converted to PDF.</summary>
    public static Document Upload(string name, DocumentFormat originalFormat, long sizeBytes, DateTimeOffset uploadedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegative(sizeBytes);
        return new Document(
            Guid.CreateVersion7(uploadedAt), name.Trim(), originalFormat, StoredFormatOf(originalFormat), sizeBytes, uploadedAt);
    }

    /// <summary>The format a file of the given format is stored in.</summary>
    public static DocumentFormat StoredFormatOf(DocumentFormat originalFormat) => originalFormat switch
    {
        DocumentFormat.Word => DocumentFormat.Pdf,
        _ => originalFormat,
    };

    /// <summary>Makes the document belong to exactly the given topics.</summary>
    public void AssignTopics(IEnumerable<ExamTopic> topics)
    {
        ArgumentNullException.ThrowIfNull(topics);
        var assigned = topics.DistinctBy(t => t.Id).ToList();
        // Changed in place, so that the links that stay are not removed and added again.
        _topics.RemoveAll(current => assigned.All(t => t.Id != current.Id));
        _topics.AddRange(assigned.Where(t => _topics.All(current => current.Id != t.Id)));
    }

    /// <summary>
    /// Whether the document's chunks were made with other settings than the <paramref name="current"/> ones,
    /// so it needs re-indexing (ADR-0002). Only a ready document has chunks to be outdated.
    /// </summary>
    public bool IsOutdated(ProcessingSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return Status == DocumentStatus.Ready && ProcessedWith != current;
    }

    /// <summary>
    /// Starts processing a ready document again, to rebuild its chunks with the current settings (ADR-0002);
    /// it ends ready or failed like a new upload.
    /// </summary>
    public void StartReindexing()
    {
        if (Status != DocumentStatus.Ready)
        {
            throw new InvalidOperationException($"Only a ready document can be re-indexed; document {Id} is {Status}.");
        }

        Status = DocumentStatus.Processing;
        ProcessedWith = null;
    }

    /// <summary>Records the size of the canonical file processing stored (the converted PDF or sanitized HTML).</summary>
    public void RecordStoredFile(long sizeBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeBytes);
        EnsureProcessing();
        SizeBytes = sizeBytes;
    }

    public void MarkReady(ProcessingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        EnsureProcessing();
        Status = DocumentStatus.Ready;
        ProcessedWith = settings;
    }

    public void MarkFailed(DocumentFailure failure)
    {
        EnsureProcessing();
        Status = DocumentStatus.Failed;
        Failure = failure;
    }

    private void EnsureProcessing()
    {
        if (Status != DocumentStatus.Processing)
        {
            throw new InvalidOperationException($"Document {Id} has already finished processing ({Status}).");
        }
    }
}

public enum DocumentFormat
{
    Pdf,

    /// <summary>Microsoft Word, <c>.doc</c> or <c>.docx</c>; only ever an original format.</summary>
    Word,

    /// <summary>A web page, <c>.html</c> or <c>.htm</c>; stored sanitized, with an anchor on each block of text.</summary>
    Html,
}

public enum DocumentStatus
{
    Processing,
    Ready,
    Failed,
}

/// <summary>Why a document could not be processed.</summary>
public enum DocumentFailure
{
    /// <summary>The file has no text that can be extracted, e.g. a scan (OCR is out of scope).</summary>
    NoExtractableText,

    /// <summary>The AI provider could not embed the chunks.</summary>
    EmbeddingFailed,

    /// <summary>The stored file is missing or cannot be read any more, so it could not be re-indexed.</summary>
    FileUnavailable,

    /// <summary>Uploaded as a PDF, but not a PDF that can be read.</summary>
    InvalidPdf,

    /// <summary>Uploaded as a Word file, but not one the converter can read.</summary>
    InvalidWord,

    /// <summary>Uploaded as an HTML file, but not text at all (e.g. a binary file).</summary>
    InvalidHtml,

    /// <summary>The Word file could not be converted to PDF for another reason, e.g. the converter is down.</summary>
    ConversionFailed,

    /// <summary>
    /// Processing failed in every attempt for an unexpected reason, or its worker stopped each time without
    /// finishing (e.g. the app crashed).
    /// </summary>
    ProcessingFailed,
}

/// <summary>What a document's chunks were made with; documents made with other settings are outdated.</summary>
public sealed record ProcessingSettings(string EmbeddingModel, int ChunkLength, int ChunkOverlap);
