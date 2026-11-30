using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Application.Usage;
using Statnice.Domain.Documents;
using Statnice.Domain.Usage;

namespace Statnice.Application.Documents.Processing;

/// <summary>
/// Turns a stored document's file into searchable chunks with the current settings: extracts its text,
/// chunks and embeds it, and marks the document ready with the settings used, or failed with the reason.
/// Upload and re-indexing (ADR-0002) both go through here, and each embedding request is recorded with its cost
/// towards the daily cost cap (F9).
/// </summary>
public sealed partial class DocumentIndexer(
    IPdfTextExtractor pdfTextExtractor,
    IHtmlTextExtractor htmlTextExtractor,
    Chunker chunker,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    DailyCostCap costCap,
    IOptions<ChunkingOptions> chunkingOptions,
    ILogger<DocumentIndexer> logger)
{
    /// <summary>Chunks embedded per request to the AI provider.</summary>
    private const int EmbeddingBatchSize = 64;

    /// <summary>The settings documents are processed with now; documents made with others are outdated.</summary>
    public ProcessingSettings CurrentSettings =>
        new(EmbeddingModel(), chunkingOptions.Value.Length, chunkingOptions.Value.Overlap);

    /// <summary>The text of a stored file, in the stored format.</summary>
    /// <exception cref="UnreadableDocumentException">The file is not a valid file of its format.</exception>
    public IReadOnlyList<TextBlock> Extract(DocumentFormat storedFormat, ReadOnlyMemory<byte> content) => storedFormat switch
    {
        DocumentFormat.Pdf => pdfTextExtractor.Extract(content),
        DocumentFormat.Html => htmlTextExtractor.Extract(content),
        _ => throw new ArgumentOutOfRangeException(nameof(storedFormat), storedFormat, "Files of this format are not stored."),
    };

    /// <summary>Chunks and embeds the text, and marks the processing document ready, or failed with the reason.</summary>
    /// <returns>The chunks to store; none when the document failed.</returns>
    public async Task<IReadOnlyCollection<Chunk>> IndexAsync(
        Document document, IReadOnlyList<TextBlock> blocks, CancellationToken cancellationToken)
    {
        var settings = CurrentSettings;
        var drafts = chunker.Split(blocks, new ChunkingSettings(settings.ChunkLength, settings.ChunkOverlap));
        if (drafts.Count == 0)
        {
            document.MarkFailed(DocumentFailure.NoExtractableText);
            return [];
        }

        try
        {
            var chunks = await EmbedAsync(document, drafts, cancellationToken);
            document.MarkReady(settings);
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
            await costCap.RecordAsync(AiCallKind.DocumentEmbedding, ProviderCost.Read(embeddings.AdditionalProperties), CancellationToken.None);
            chunks.AddRange(batch.Zip(embeddings, (draft, embedding) =>
                new Chunk(document.Id, chunks.Count, draft.Text, draft.Location, embedding.Vector)));
        }

        return chunks;
    }

    private string EmbeddingModel() =>
        embeddingGenerator.GetService<EmbeddingGeneratorMetadata>()?.DefaultModelId
        ?? throw new InvalidOperationException("The embedding generator does not report its model.");

    [LoggerMessage(LogLevel.Error, "Embedding the chunks of document {DocumentId} failed")]
    private partial void LogEmbeddingFailed(Exception exception, Guid documentId);
}
