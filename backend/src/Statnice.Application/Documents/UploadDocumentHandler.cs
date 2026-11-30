using Microsoft.Extensions.Options;
using Statnice.Application.Documents.Processing;
using Statnice.Application.Topics;
using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>
/// Use case: the admin uploads a document (F2). Only the cheap checks happen here: size, extension and exam topics
/// (F6). The original file is stored under a staging key, the document is created as processing and a processing job
/// is queued for the background worker (L3, <see cref="ProcessDocumentJobHandler"/>), which converts, extracts, chunks
/// and embeds it; the document ends ready or failed there.
/// </summary>
public sealed class UploadDocumentHandler(
    IDocumentRepository documents,
    IExamTopicRepository topics,
    IFileStorage files,
    IProcessingQueue queue,
    OutdatedDocuments outdated,
    IOptions<UploadOptions> uploadOptions,
    TimeProvider clock)
{
    public async Task<UploadResult> HandleAsync(
        UploadedFile file, IReadOnlyCollection<Guid> topicIds, CancellationToken cancellationToken)
    {
        var maxBytes = uploadOptions.Value.MaxFileSizeBytes;
        if (file.Length > maxBytes)
        {
            return new UploadResult.Rejected(UploadRejection.FileTooLarge);
        }

        var originalFormat = DocumentFiles.FormatOf(file.FileName);
        if (originalFormat is null)
        {
            return new UploadResult.Rejected(UploadRejection.UnsupportedFileType);
        }

        var assignedTopics = await TopicAssignment.FindAllAsync(topics, topicIds, cancellationToken);
        if (assignedTopics is null)
        {
            return new UploadResult.Rejected(UploadRejection.UnknownTopic);
        }

        var content = await ReadAsync(file.Content, maxBytes, cancellationToken);
        if (content is null)
        {
            return new UploadResult.Rejected(UploadRejection.FileTooLarge);
        }

        var now = clock.GetUtcNow();
        var document = Document.Upload(Path.GetFileName(file.FileName), originalFormat.Value, content.Length, now);
        document.AssignTopics(assignedTopics);
        using (var stream = new MemoryStream(content, writable: false))
        {
            await files.SaveAsync(DocumentFiles.StagingKey(document), stream, cancellationToken);
        }

        documents.Add(document);
        await queue.EnqueueAsync(ProcessingJob.Process(document, now), cancellationToken);
        // The document as accepted, not re-read: the woken worker may already have finished it by now.
        return new UploadResult.Uploaded(outdated.ForAdmin(document));
    }

    /// <summary>Reads the file into memory, or returns <c>null</c> once it turns out longer than allowed.</summary>
    private static async Task<byte[]?> ReadAsync(Stream content, long maxBytes, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}

/// <summary>An uploaded file as it arrives.</summary>
public sealed record UploadedFile(string FileName, long Length, Stream Content);

public abstract record UploadResult
{
    private UploadResult()
    {
    }

    /// <summary>The document was created, as stored; it is processing until its job has run.</summary>
    public sealed record Uploaded(AdminDocument Document) : UploadResult;

    /// <summary>The file was not accepted and nothing was stored.</summary>
    public sealed record Rejected(UploadRejection Reason) : UploadResult;
}

public enum UploadRejection
{
    /// <summary>Not a format the app accepts (by its extension).</summary>
    UnsupportedFileType,

    /// <summary>One of the topics to assign does not exist.</summary>
    UnknownTopic,

    /// <summary>Larger than <see cref="UploadOptions.MaxFileSizeMegabytes"/>.</summary>
    FileTooLarge,
}
