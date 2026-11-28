namespace Statnice.Domain.Documents;

/// <summary>
/// An uploaded coursework document. It is created as <see cref="DocumentStatus.Processing"/> and
/// ends either <see cref="DocumentStatus.Ready"/> (its chunks are searchable) or
/// <see cref="DocumentStatus.Failed"/> with the reason.
/// </summary>
public sealed class Document
{
    private Document(Guid id, string name, DocumentFormat format, long sizeBytes, DateTimeOffset uploadedAt)
    {
        Id = id;
        Name = name;
        Format = format;
        SizeBytes = sizeBytes;
        UploadedAt = uploadedAt;
        Status = DocumentStatus.Processing;
    }

    public Guid Id { get; private set; }

    /// <summary>The uploaded file's name, shown to users and used for downloads.</summary>
    public string Name { get; private set; }

    public DocumentFormat Format { get; private set; }

    public long SizeBytes { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    public DocumentStatus Status { get; private set; }

    /// <summary>Why processing failed, when <see cref="Status"/> is <see cref="DocumentStatus.Failed"/>.</summary>
    public DocumentFailure? Failure { get; private set; }

    /// <summary>The settings the chunks were made with (ADR-0002), once the document is ready.</summary>
    public ProcessingSettings? ProcessedWith { get; private set; }

    public static Document Upload(string name, DocumentFormat format, long sizeBytes, DateTimeOffset uploadedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegative(sizeBytes);
        return new Document(Guid.CreateVersion7(uploadedAt), name.Trim(), format, sizeBytes, uploadedAt);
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
}

/// <summary>What a document's chunks were made with; documents made with other settings are outdated.</summary>
public sealed record ProcessingSettings(string EmbeddingModel, int ChunkLength, int ChunkOverlap);
