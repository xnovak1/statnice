using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Application.Usage;
using Statnice.Domain.Documents;
using Statnice.Domain.Usage;

namespace Statnice.Application.Tests.Documents;

/// <summary>
/// The background worker's use case (L3): it claims the next processing job, turns the staged upload into the
/// canonical file, indexes it and completes the job. Every port is an in-memory fake; extracted text is one
/// paragraph per line of the file, and a file starting with "broken" cannot be read.
/// </summary>
public sealed class ProcessDocumentJobTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryDocuments _documents = new();
    private readonly InMemoryQueue _queue = new();
    private readonly InMemoryFiles _files = new();
    private readonly FakeConverter _converter = new();

    [Fact]
    public async Task Without_a_job_there_is_nothing_to_run()
    {
        Assert.False(await Handler().RunNextAsync(Ct));
    }

    [Fact]
    public async Task A_pdf_is_stored_as_the_canonical_file_indexed_and_its_job_completed()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");

        Assert.True(await Handler().RunNextAsync(Ct));

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal(["Graphs have vertices."], _documents.Chunks[document.Id].Select(c => c.Text));
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
        Assert.Empty(_queue.Jobs);
    }

    [Fact]
    public async Task A_word_file_is_converted_and_only_the_pdf_is_kept_with_its_size()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");

        await Handler().RunNextAsync(Ct);

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
        Assert.Equal("PDF of Trees have no cycles.", _files.Text($"documents/{document.Id:N}.pdf"));
        Assert.Equal("PDF of Trees have no cycles.".Length, document.SizeBytes);
        Assert.Equal(["PDF of Trees have no cycles."], _documents.Chunks[document.Id].Select(c => c.Text));
    }

    [Fact]
    public async Task An_html_file_is_stored_sanitized()
    {
        var document = Upload("Grafy.html", DocumentFormat.Html, "Forests are graphs.");

        await Handler().RunNextAsync(Ct);

        Assert.Equal([$"documents/{document.Id:N}.html"], _files.Keys);
        Assert.Equal("sanitized Forests are graphs.", _files.Text($"documents/{document.Id:N}.html"));
    }

    [Theory]
    [InlineData("broken.pdf", DocumentFormat.Pdf, DocumentFailure.InvalidPdf)]
    [InlineData("broken.docx", DocumentFormat.Word, DocumentFailure.InvalidWord)]
    [InlineData("broken.html", DocumentFormat.Html, DocumentFailure.InvalidHtml)]
    public async Task An_unreadable_file_ends_failed_with_the_reason_and_nothing_stored(
        string name, DocumentFormat format, DocumentFailure failure)
    {
        var document = Upload(name, format, "broken file");

        await Handler().RunNextAsync(Ct);

        Assert.Equal((DocumentStatus.Failed, failure), (document.Status, document.Failure));
        Assert.Empty(_files.Keys);
        Assert.Empty(_queue.Jobs);
    }

    [Fact]
    public async Task A_word_file_the_converter_cannot_convert_ends_failed_with_conversion_failed()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _converter.Unavailable = true;

        await Handler().RunNextAsync(Ct);

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.ConversionFailed), (document.Status, document.Failure));
        Assert.Empty(_queue.Jobs);
    }

    [Fact]
    public async Task A_file_without_text_ends_failed_with_no_extractable_text_and_keeps_its_canonical_file()
    {
        var document = Upload("scan.pdf", DocumentFormat.Pdf, "");

        await Handler().RunNextAsync(Ct);

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.NoExtractableText), (document.Status, document.Failure));
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
    }

    [Fact]
    public async Task A_job_interrupted_after_storing_the_canonical_file_indexes_that_file_when_run_again()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _files.Delete($"staging/{document.Id:N}.docx");
        _files.Put($"documents/{document.Id:N}.pdf", "PDF of Trees have no cycles.");

        await Handler().RunNextAsync(Ct);

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal(["PDF of Trees have no cycles."], _documents.Chunks[document.Id].Select(c => c.Text));
        Assert.Equal(0, _converter.Calls);
    }

    [Fact]
    public async Task A_job_whose_document_was_deleted_completes_without_doing_anything()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        _documents.Stored.Remove(document.Id);

        Assert.True(await Handler().RunNextAsync(Ct));

        Assert.Empty(_queue.Jobs);
        Assert.DoesNotContain(document.Id, _documents.Chunks.Keys);
    }

    [Fact]
    public async Task A_job_cancelled_because_the_app_stops_goes_back_to_the_queue_unfinished()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        using var stopping = new CancellationTokenSource();
        var embeddings = new FakeEmbeddings { OnCall = stopping.Cancel };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Handler(embeddings).RunNextAsync(stopping.Token));

        Assert.Equal(DocumentStatus.Processing, document.Status);
        var job = Assert.Single(_queue.Jobs);
        Assert.Null(job.LeaseUntil);
    }

    private Document Upload(string name, DocumentFormat format, string text)
    {
        var document = Document.Upload(name, format, text.Length, Now);
        _files.Put(DocumentFiles.StagingKey(document), text);
        _documents.Add(document);
        _documents.Stored[document.Id] = document;
        _queue.Jobs.Add(ProcessingJob.Process(document, Now));
        return document;
    }

    private ProcessDocumentJobHandler Handler(FakeEmbeddings? embeddings = null)
    {
        var clock = new FixedClock(Now);
        var costCap = new DailyCostCap(
            new NullLedger(), Options.Create(new CostCapOptions { DailyLimit = 1m }), clock, NullLogger<DailyCostCap>.Instance);
        var indexer = new DocumentIndexer(
            new LineExtractor(),
            new LineExtractor(),
            new Chunker(new WordCounter()),
            embeddings ?? new FakeEmbeddings(),
            costCap,
            Options.Create(new ChunkingOptions { Length = 100, Overlap = 0 }),
            NullLogger<DocumentIndexer>.Instance);
        return new ProcessDocumentJobHandler(
            _queue, _documents, _files, new LineExtractor(), _converter, indexer, clock,
            NullLogger<ProcessDocumentJobHandler>.Instance);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class NullLedger : IUsageLedger
    {
        public Task RecordAsync(UsageEntry entry, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<UsageTotal> TotalAsync(DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) =>
            Task.FromResult(new UsageTotal(0, 0m));
    }

    private sealed class WordCounter : ITokenCounter
    {
        public int CountTokens(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    /// <summary>PDF and HTML alike: one paragraph per line; a file starting with "broken" cannot be read.</summary>
    private sealed class LineExtractor : IPdfTextExtractor, IHtmlTextExtractor
    {
        public IReadOnlyList<TextBlock> Extract(ReadOnlyMemory<byte> file)
        {
            var text = System.Text.Encoding.UTF8.GetString(file.Span);
            if (text.StartsWith("broken", StringComparison.Ordinal))
            {
                throw new UnreadableDocumentException("Unreadable.");
            }

            return [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => new TextBlock(TextBlockKind.Paragraph, [.. line.Split(' ').Select(w => new PositionedWord(w, null))]))];
        }

        public byte[] Sanitize(ReadOnlyMemory<byte> upload)
        {
            var text = System.Text.Encoding.UTF8.GetString(upload.Span);
            return text.StartsWith("broken", StringComparison.Ordinal)
                ? throw new UnreadableDocumentException("Not text.")
                : System.Text.Encoding.UTF8.GetBytes($"sanitized {text}");
        }
    }

    private sealed class FakeConverter : IPdfConverter
    {
        public bool Unavailable { get; set; }

        public int Calls { get; private set; }

        public Task<byte[]> ConvertAsync(ReadOnlyMemory<byte> content, string fileName, CancellationToken cancellationToken)
        {
            Calls++;
            var text = System.Text.Encoding.UTF8.GetString(content.Span);
            return Unavailable ? throw new PdfConversionException("Gotenberg is down.")
                : text.StartsWith("broken", StringComparison.Ordinal) ? throw new UnreadableDocumentException("Not Word.")
                : Task.FromResult(System.Text.Encoding.UTF8.GetBytes($"PDF of {text}"));
        }
    }

    private sealed class FakeEmbeddings : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Action? OnCall { get; init; }

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            OnCall?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(
                values.Select(_ => new Embedding<float>(new float[Chunk.EmbeddingDimension]))));
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType == typeof(EmbeddingGeneratorMetadata) ? new EmbeddingGeneratorMetadata("fake", null, "fake/model") : null;

        public void Dispose()
        {
        }
    }

    private sealed class InMemoryFiles : IFileStorage
    {
        private readonly Dictionary<string, byte[]> _files = [];

        public IReadOnlyList<string> Keys => [.. _files.Keys.Order(StringComparer.Ordinal)];

        public void Put(string key, string text) => _files[key] = System.Text.Encoding.UTF8.GetBytes(text);

        public string Text(string key) => System.Text.Encoding.UTF8.GetString(_files[key]);

        public void Delete(string key) => _files.Remove(key);

        public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            _files[key] = buffer.ToArray();
        }

        public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(_files.TryGetValue(key, out var content) ? new MemoryStream(content) : null);

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            _files.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryQueue : IProcessingQueue
    {
        public List<ProcessingJob> Jobs { get; } = [];

        public Task EnqueueAsync(ProcessingJob job, CancellationToken cancellationToken)
        {
            Jobs.Add(job);
            return Task.CompletedTask;
        }

        public Task<ProcessingJob?> ClaimNextAsync(DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
        {
            var job = Jobs.Where(j => j.AvailableAt <= now && (j.LeaseUntil is null || j.LeaseUntil <= now))
                .OrderBy(j => j.AvailableAt)
                .FirstOrDefault();
            job?.Claim(leaseUntil);
            return Task.FromResult(job);
        }

        public Task CompleteAsync(Guid jobId, CancellationToken cancellationToken)
        {
            Jobs.RemoveAll(j => j.Id == jobId);
            return Task.CompletedTask;
        }

        public Task ReleaseAsync(Guid jobId, CancellationToken cancellationToken)
        {
            Jobs.Single(j => j.Id == jobId).Release();
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryDocuments : IDocumentRepository
    {
        /// <summary>The saved documents; the fake keeps the same instances, like a tracked entity.</summary>
        public Dictionary<Guid, Document> Stored { get; } = [];

        public Dictionary<Guid, IReadOnlyCollection<Chunk>> Chunks { get; } = [];

        public void Add(Document document)
        {
        }

        public Task SaveProcessedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken)
        {
            Chunks[document.Id] = chunks;
            return Task.CompletedTask;
        }

        public Task SaveReindexedAsync(Document document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken) =>
            SaveProcessedAsync(document, chunks, cancellationToken);

        public Task<IReadOnlyList<Document>> ListAsync(Guid? topicId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Document>>([.. Stored.Values]);

        public Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Stored.GetValueOrDefault(id));

        public Task<Document?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) => FindAsync(id, cancellationToken);

        public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Stored.Remove(id));

        public Task<IReadOnlyList<Chunk>> ListChunksAsync(Guid documentId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Chunk>>([.. Chunks.GetValueOrDefault(documentId, [])]);
    }
}
