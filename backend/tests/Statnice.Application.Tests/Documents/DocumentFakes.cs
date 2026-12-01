using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Application.Topics;
using Statnice.Application.Usage;
using Statnice.Domain.Documents;
using Statnice.Domain.Topics;
using Statnice.Domain.Usage;

namespace Statnice.Application.Tests.Documents;

/// <summary>
/// In-memory fakes at the document ports, shared by the document use case tests. Extracted text is one paragraph
/// per line of the file, and a file starting with "broken" cannot be read.
/// </summary>
internal static class DocumentFakes
{
    /// <summary>A real <see cref="DocumentIndexer"/> over the fakes: chunks of up to 100 words, no cost.</summary>
    public static DocumentIndexer Indexer(DateTimeOffset now, FakeEmbeddings? embeddings = null)
    {
        var clock = new FixedClock(now);
        var costCap = new DailyCostCap(
            new NullLedger(), Options.Create(new CostCapOptions { DailyLimit = 1m }), clock, NullLogger<DailyCostCap>.Instance);
        return new DocumentIndexer(
            new LineExtractor(),
            new LineExtractor(),
            new Chunker(new WordCounter()),
            embeddings ?? new FakeEmbeddings(),
            costCap,
            Options.Create(new ChunkingOptions { Length = 100, Overlap = 0 }),
            NullLogger<DocumentIndexer>.Instance);
    }
}

/// <summary>A clock that stands still until a test moves it.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class NullLedger : IUsageLedger
{
    public Task RecordAsync(UsageEntry entry, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<UsageTotal> TotalAsync(DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) =>
        Task.FromResult(new UsageTotal(0, 0m));
}

internal sealed class WordCounter : ITokenCounter
{
    public int CountTokens(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
}

/// <summary>PDF and HTML alike: one paragraph per line; a file starting with "broken" cannot be read.</summary>
internal sealed class LineExtractor : IPdfTextExtractor, IHtmlTextExtractor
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

internal sealed class FakeConverter : IPdfConverter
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

internal sealed class FakeEmbeddings : IEmbeddingGenerator<string, Embedding<float>>
{
    public Action? OnCall { get; init; }

    /// <summary>Exceptions the next calls fail with, one per call, like an unavailable provider.</summary>
    public Queue<Exception> Failures { get; } = new();

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        OnCall?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        if (Failures.TryDequeue(out var failure))
        {
            throw failure;
        }

        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(
            values.Select(_ => new Embedding<float>(new float[Chunk.EmbeddingDimension]))));
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(EmbeddingGeneratorMetadata) ? new EmbeddingGeneratorMetadata("fake", null, "fake/model") : null;

    public void Dispose()
    {
    }
}

internal sealed class InMemoryFiles : IFileStorage
{
    private readonly Dictionary<string, byte[]> _files = [];

    public IReadOnlyList<string> Keys => [.. _files.Keys.Order(StringComparer.Ordinal)];

    public void Put(string key, string text) => _files[key] = System.Text.Encoding.UTF8.GetBytes(text);

    public string Text(string key) => System.Text.Encoding.UTF8.GetString(_files[key]);

    public void Delete(string key) => _files.Remove(key);

    /// <summary>When set, saving a file fails with it, like a full disk.</summary>
    public Exception? SaveFailure { get; set; }

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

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

/// <summary>
/// The queue for one worker, completing jobs into <paramref name="documents"/>. It keeps the instances it was given,
/// so a claim is the job itself: a claim is lost once the job is gone.
/// </summary>
internal sealed class InMemoryQueue(InMemoryDocuments documents) : IProcessingJobs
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

    public Task<JobCompletion> CompleteAsync(
        ProcessingJob claim, Document? document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken)
    {
        if (document is not null && !documents.Stored.ContainsKey(document.Id))
        {
            return Task.FromResult(JobCompletion.DocumentDeleted);
        }

        if (!Jobs.Remove(claim))
        {
            return Task.FromResult(document is null ? JobCompletion.DocumentDeleted : JobCompletion.LeaseLost);
        }

        if (document is not null)
        {
            documents.Chunks[document.Id] = chunks;
        }

        return Task.FromResult(JobCompletion.Completed);
    }

    public Task ReleaseAsync(ProcessingJob claim, CancellationToken cancellationToken)
    {
        claim.Release();
        return Task.CompletedTask;
    }

    public Task<bool> RetryLaterAsync(
        ProcessingJob claim, DateTimeOffset availableAt, DocumentFailure? failure, CancellationToken cancellationToken)
    {
        claim.RetryLater(availableAt, failure);
        return Task.FromResult(Jobs.Contains(claim));
    }

    public Task<bool> RenewLeaseAsync(ProcessingJob claim, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        claim.RenewLease(leaseUntil);
        return Task.FromResult(Jobs.Contains(claim));
    }
}

internal sealed class InMemoryDocuments : IDocumentRepository
{
    /// <summary>The saved documents; the fake keeps the same instances, like a tracked entity.</summary>
    public Dictionary<Guid, Document> Stored { get; } = [];

    public Dictionary<Guid, IReadOnlyCollection<Chunk>> Chunks { get; } = [];

    /// <summary>Documents added but not saved yet; the queue's enqueue saves them.</summary>
    public List<Document> Pending { get; } = [];

    public void Add(Document document) => Pending.Add(document);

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

internal sealed class InMemoryTopics : IExamTopicRepository
{
    public List<ExamTopic> Topics { get; } = [];

    public Task<IReadOnlyList<ExamTopic>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExamTopic>>([.. Topics.OrderBy(t => t.Name, StringComparer.Ordinal)]);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Topics.Any(t => t.Id == id));

    public Task<bool> NameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        Task.FromResult(Topics.Any(t => t.Name == name && t.Id != exceptId));

    public Task AddAsync(ExamTopic topic, CancellationToken cancellationToken)
    {
        Topics.Add(topic);
        return Task.CompletedTask;
    }

    public Task<ExamTopic?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Topics.SingleOrDefault(t => t.Id == id));

    public Task<IReadOnlyList<ExamTopic>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExamTopic>>([.. Topics.Where(t => ids.Contains(t.Id)).OrderBy(t => t.Name, StringComparer.Ordinal)]);

    public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Topics.RemoveAll(t => t.Id == id) > 0);
}
