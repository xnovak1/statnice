using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Application.Documents.Processing;
using Statnice.Application.Topics;
using Statnice.Domain.Documents;

namespace Statnice.Application.Documents;

/// <summary>
/// Use case: the admin uploads a document. Processing is synchronous in v1: a Word file is converted
/// to PDF, an HTML file is sanitized, the file is stored, its text extracted, chunked and embedded, and the
/// document ends ready or failed before this returns. The admin assigns it zero or more exam topics (F6).
/// </summary>
public sealed partial class UploadDocumentHandler(
    IDocumentRepository documents,
    IExamTopicRepository topics,
    IFileStorage files,
    IPdfTextExtractor pdfTextExtractor,
    IHtmlTextExtractor htmlTextExtractor,
    IPdfConverter pdfConverter,
    Chunker chunker,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IOptions<ChunkingOptions> chunkingOptions,
    IOptions<UploadOptions> uploadOptions,
    TimeProvider clock,
    ILogger<UploadDocumentHandler> logger)
{
    /// <summary>Chunks embedded per request to the AI provider.</summary>
    private const int EmbeddingBatchSize = 64;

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

        var invalid = originalFormat switch
        {
            DocumentFormat.Word => UploadRejection.InvalidWord,
            DocumentFormat.Html => UploadRejection.InvalidHtml,
            _ => UploadRejection.InvalidPdf,
        };
        IReadOnlyList<TextBlock> blocks;
        try
        {
            if (originalFormat == DocumentFormat.Html)
            {
                // Only the sanitized file is stored, so what visitors open or download has no active content.
                (content, blocks) = htmlTextExtractor.Extract(content);
            }
            else
            {
                if (originalFormat == DocumentFormat.Word)
                {
                    content = await pdfConverter.ConvertAsync(content, Path.GetFileName(file.FileName), cancellationToken);
                }

                blocks = pdfTextExtractor.Extract(content);
            }
        }
        catch (UnreadableDocumentException)
        {
            return new UploadResult.Rejected(invalid);
        }
        catch (PdfConversionException exception)
        {
            LogConversionFailed(exception);
            return new UploadResult.Rejected(UploadRejection.ConversionFailed);
        }

        var document = Document.Upload(Path.GetFileName(file.FileName), originalFormat.Value, content.Length, clock.GetUtcNow());
        document.AssignTopics(assignedTopics);
        using (var stream = new MemoryStream(content, writable: false))
        {
            await files.SaveAsync(DocumentFiles.StorageKey(document), stream, cancellationToken);
        }

        await documents.AddAsync(document, cancellationToken);

        var chunks = await ProcessAsync(document, blocks, cancellationToken);
        await documents.SaveProcessedAsync(document, chunks, cancellationToken);
        LogProcessed(document.Id, document.Status, chunks.Count);
        return new UploadResult.Uploaded((await documents.FindAsync(document.Id, cancellationToken))!);
    }

    /// <summary>Chunks and embeds the text, and marks the document ready, or failed with the reason.</summary>
    private async Task<IReadOnlyCollection<Chunk>> ProcessAsync(
        Document document, IReadOnlyList<TextBlock> blocks, CancellationToken cancellationToken)
    {
        var settings = new ChunkingSettings(chunkingOptions.Value.Length, chunkingOptions.Value.Overlap);
        var drafts = chunker.Split(blocks, settings);
        if (drafts.Count == 0)
        {
            document.MarkFailed(DocumentFailure.NoExtractableText);
            return [];
        }

        try
        {
            var chunks = await EmbedAsync(document, drafts, cancellationToken);
            document.MarkReady(new ProcessingSettings(EmbeddingModel(), settings.Length, settings.Overlap));
            return chunks;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogEmbeddingFailed(exception, document.Id);
            document.MarkFailed(DocumentFailure.EmbeddingFailed);
            return [];
        }
    }

    private async Task<List<Chunk>> EmbedAsync(
        Document document, IReadOnlyList<ChunkDraft> drafts, CancellationToken cancellationToken)
    {
        var chunks = new List<Chunk>(drafts.Count);
        foreach (var batch in drafts.Chunk(EmbeddingBatchSize))
        {
            var embeddings = await embeddingGenerator.GenerateAsync(batch.Select(d => d.Text), cancellationToken: cancellationToken);
            chunks.AddRange(batch.Zip(embeddings, (draft, embedding) =>
                new Chunk(document.Id, chunks.Count, draft.Text, draft.Location, embedding.Vector)));
        }

        return chunks;
    }

    private string EmbeddingModel() =>
        embeddingGenerator.GetService<EmbeddingGeneratorMetadata>()?.DefaultModelId
        ?? throw new InvalidOperationException("The embedding generator does not report its model.");

    [LoggerMessage(LogLevel.Information, "Processed document {DocumentId}: {Status} with {ChunkCount} chunks")]
    private partial void LogProcessed(Guid documentId, DocumentStatus status, int chunkCount);

    [LoggerMessage(LogLevel.Error, "Converting an uploaded file to PDF failed")]
    private partial void LogConversionFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "Embedding the chunks of document {DocumentId} failed")]
    private partial void LogEmbeddingFailed(Exception exception, Guid documentId);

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

    /// <summary>The document was created, as stored; it is ready or failed with the reason.</summary>
    public sealed record Uploaded(Document Document) : UploadResult;

    /// <summary>The file was not accepted and nothing was stored.</summary>
    public sealed record Rejected(UploadRejection Reason) : UploadResult;
}

public enum UploadRejection
{
    /// <summary>Not a format the app accepts (by its extension).</summary>
    UnsupportedFileType,

    /// <summary>Named as a PDF, but not a PDF that can be read.</summary>
    InvalidPdf,

    /// <summary>Named as a Word file, but not one the converter can read.</summary>
    InvalidWord,

    /// <summary>Named as an HTML file, but not text at all (e.g. a binary file).</summary>
    InvalidHtml,

    /// <summary>The Word file could not be converted to PDF for another reason, e.g. the converter is down.</summary>
    ConversionFailed,

    /// <summary>One of the topics to assign does not exist.</summary>
    UnknownTopic,

    /// <summary>Larger than <see cref="UploadOptions.MaxFileSizeMegabytes"/>.</summary>
    FileTooLarge,
}
