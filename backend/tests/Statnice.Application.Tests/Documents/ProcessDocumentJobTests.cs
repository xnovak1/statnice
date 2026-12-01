using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;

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
    private readonly InMemoryQueue _queue;
    private readonly InMemoryFiles _files = new();
    private readonly FakeConverter _converter = new();
    private readonly FixedClock _clock = new(Now);

    public ProcessDocumentJobTests() => _queue = new InMemoryQueue(_documents);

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
    public async Task A_word_file_the_converter_cannot_convert_is_retried_later_with_its_original_kept()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _converter.Unavailable = true;

        Assert.True(await Handler().RunNextAsync(Ct));

        Assert.Equal(DocumentStatus.Processing, document.Status);
        var job = Assert.Single(_queue.Jobs);
        Assert.Equal((Now + TimeSpan.FromSeconds(30), (DateTimeOffset?)null, DocumentFailure.ConversionFailed), (job.AvailableAt, job.LeaseUntil, job.LastFailure));
        Assert.Equal([$"staging/{document.Id:N}.docx"], _files.Keys);
    }

    [Fact]
    public async Task Each_retry_waits_twice_as_long_as_the_one_before()
    {
        Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _converter.Unavailable = true;
        var handler = Handler(maxAttempts: 4);

        var availableAt = new List<DateTimeOffset>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            _clock.Now = _queue.Jobs.Single().AvailableAt;
            await handler.RunNextAsync(Ct);
            availableAt.Add(_queue.Jobs.Single().AvailableAt);
        }

        Assert.Equal(
            [Now + TimeSpan.FromSeconds(30), Now + TimeSpan.FromSeconds(30 + 60), Now + TimeSpan.FromSeconds(30 + 60 + 120)],
            availableAt);
    }

    [Fact]
    public async Task A_job_retried_too_early_is_not_claimed()
    {
        Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _converter.Unavailable = true;
        var handler = Handler();
        await handler.RunNextAsync(Ct);

        _clock.Now = Now + TimeSpan.FromSeconds(29);

        Assert.False(await handler.RunNextAsync(Ct));
    }

    [Fact]
    public async Task A_word_file_the_converter_cannot_convert_in_any_attempt_ends_failed_with_conversion_failed_and_nothing_kept()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _converter.Unavailable = true;

        await RunUntilQueueEmptyAsync(Handler(maxAttempts: 3));

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.ConversionFailed), (document.Status, document.Failure));
        Assert.Equal(3, _converter.Calls);
        Assert.Empty(_files.Keys);
    }

    [Fact]
    public async Task Embedding_that_fails_once_and_then_succeeds_ends_ready()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        var embeddings = new FakeEmbeddings();
        embeddings.Failures.Enqueue(new HttpRequestException("OpenRouter is down."));

        await RunUntilQueueEmptyAsync(Handler(embeddings: embeddings));

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal(["Graphs have vertices."], _documents.Chunks[document.Id].Select(c => c.Text));
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
    }

    [Fact]
    public async Task An_embedding_request_that_times_out_is_retried()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        var embeddings = new FakeEmbeddings();
        embeddings.Failures.Enqueue(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));

        await Handler(embeddings: embeddings).RunNextAsync(Ct);

        Assert.Equal(DocumentStatus.Processing, document.Status);
        Assert.Equal(DocumentFailure.EmbeddingFailed, Assert.Single(_queue.Jobs).LastFailure);
    }

    [Fact]
    public async Task Embedding_that_fails_in_every_attempt_ends_failed_with_embedding_failed()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        var embeddings = new FakeEmbeddings();
        for (var i = 0; i < 3; i++)
        {
            embeddings.Failures.Enqueue(new HttpRequestException("OpenRouter is down."));
        }

        await RunUntilQueueEmptyAsync(Handler(embeddings: embeddings, maxAttempts: 3));

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.EmbeddingFailed), (document.Status, document.Failure));
        Assert.Empty(embeddings.Failures);
    }

    [Fact]
    public async Task A_reindex_whose_embedding_fails_in_every_attempt_ends_failed_without_its_old_chunks()
    {
        var document = Document.Upload("Grafy.pdf", DocumentFormat.Pdf, 10, Now);
        document.MarkReady(new ProcessingSettings("old/model", 100, 0));
        _documents.Stored[document.Id] = document;
        _documents.Chunks[document.Id] = [new Chunk(document.Id, 0, "Old chunk.", new ChunkLocation(1, null, []), new float[Chunk.EmbeddingDimension])];
        _files.Put(DocumentFiles.StorageKey(document), "Graphs have vertices.");
        document.StartReindexing();
        _queue.Jobs.Add(ProcessingJob.Reindex(document, Now));
        var embeddings = new FakeEmbeddings();
        for (var i = 0; i < 2; i++)
        {
            embeddings.Failures.Enqueue(new HttpRequestException("OpenRouter is down."));
        }

        await RunUntilQueueEmptyAsync(Handler(embeddings: embeddings, maxAttempts: 2));

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.EmbeddingFailed), (document.Status, document.Failure));
        Assert.Empty(_documents.Chunks[document.Id]);
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
    }

    [Fact]
    public async Task An_unexpected_error_in_every_attempt_ends_failed_with_processing_failed()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        _files.SaveFailure = new IOException("The disk is full.");

        await RunUntilQueueEmptyAsync(Handler(maxAttempts: 2));

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.ProcessingFailed), (document.Status, document.Failure));
        Assert.Empty(_files.Keys);
    }

    [Fact]
    public async Task A_job_whose_worker_died_in_every_attempt_ends_failed_without_another_try()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        // Each claim counts an attempt; the worker died before it finished, so the lease ran out.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            _queue.Jobs.Single().Claim(Now);
        }

        Assert.True(await Handler(maxAttempts: 3).RunNextAsync(Ct));

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.ProcessingFailed), (document.Status, document.Failure));
        Assert.Equal(0, _converter.Calls);
        Assert.Empty(_queue.Jobs);
        Assert.Empty(_files.Keys);
    }

    [Fact]
    public async Task A_claimed_job_holds_a_lease_of_the_configured_length()
    {
        Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        DateTimeOffset? lease = null;
        var embeddings = new FakeEmbeddings { OnCall = () => lease = _queue.Jobs.Single().LeaseUntil };

        await Handler(embeddings: embeddings, leaseMinutes: 7).RunNextAsync(Ct);

        Assert.Equal(Now + TimeSpan.FromMinutes(7), lease);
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

    /// <summary>Runs the jobs, moving the clock to each retry, until the queue is empty.</summary>
    private async Task RunUntilQueueEmptyAsync(ProcessDocumentJobHandler handler)
    {
        for (var run = 0; _queue.Jobs.Count > 0; run++)
        {
            Assert.True(run < 20, "The queue was still not empty after 20 runs.");
            _clock.Now = Max(_clock.Now, _queue.Jobs.Min(j => j.AvailableAt));
            await handler.RunNextAsync(Ct);
        }
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private ProcessDocumentJobHandler Handler(FakeEmbeddings? embeddings = null, int maxAttempts = 3, int leaseMinutes = 15) =>
        new(
            _queue, _documents, _files, new DocumentFormats(new LineExtractor(), new LineExtractor(), _converter),
            DocumentFakes.Indexer(Now, embeddings), _clock,
            Options.Create(new ProcessingOptions { PollIntervalSeconds = 2, Concurrency = 1, LeaseMinutes = leaseMinutes, MaxAttempts = maxAttempts }),
            NullLogger<ProcessDocumentJobHandler>.Instance);
}
