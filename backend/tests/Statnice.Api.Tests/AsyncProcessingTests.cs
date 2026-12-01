using System.Net;
using System.Net.Http.Json;
using System.Text;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>
/// Asynchronous processing (L3): an upload only checks the cheap things, stores the original file and queues a
/// processing job, and returns 202; the background worker converts, extracts, chunks and embeds it. Word files
/// are covered by <see cref="WordDocumentsTests"/>, which run a real Gotenberg.
/// </summary>
public sealed class AsyncProcessingTests(PostgresFixture postgres) : IDisposable
{
    private readonly string _storagePath = Path.Combine(Path.GetTempPath(), $"statnice-processing-{Guid.NewGuid():N}");

    [Fact]
    public async Task An_upload_is_accepted_as_processing_and_then_ends_ready_and_searchable()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));

        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var accepted = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal(("Grafy.pdf", "processing", (string?)null), (accepted!.Name, accepted.Status, accepted.Failure));
        var processed = await WaitUntilProcessedAsync(admin, accepted.Id);
        Assert.Equal(("ready", (string?)null), (processed.Status, processed.Failure));
        Assert.Single((await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(accepted.Id), Ct))!);
        Assert.Equal([$"documents/{accepted.Id:N}.pdf"], factory.StoredFiles().Select(ForwardSlashes));
    }

    [Fact]
    public async Task Several_uploads_in_a_row_are_all_accepted_at_once_and_all_end_ready()
    {
        await using var factory = new ApiFactory(postgres);
        factory.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var admin = await LogInAsync(factory);

        // Processing is held up, yet every upload is answered.
        var uploads = new List<HttpResponseMessage>();
        foreach (var name in new[] { "Grafy.pdf", "Matice.pdf", "Stromy.pdf" })
        {
            uploads.Add(await UploadAsync(admin, name, TestPdfs.WithText([(12, $"The text of {name}.")])));
        }

        Assert.All(uploads, u => Assert.Equal(HttpStatusCode.Accepted, u.StatusCode));
        Assert.All((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!, d => Assert.Equal("processing", d.Status));
        factory.Embeddings.Gate.SetResult();
        foreach (var upload in uploads)
        {
            Assert.Equal("ready", (await ProcessedAsync(admin, upload)).Status);
        }
    }

    [Theory]
    [InlineData("This is a text file renamed to .pdf")]
    [InlineData("%PDF-1.7\nthe header of a PDF and nothing else")]
    public async Task A_file_that_is_not_a_valid_pdf_ends_failed_with_invalid_pdf_and_nothing_is_kept(string content)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var document = await UploadProcessedAsync(admin, "broken.PDF", Encoding.UTF8.GetBytes(content));

        Assert.Equal(("failed", "invalidPdf"), (document.Status, document.Failure));
        Assert.Empty(factory.StoredFiles());
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Fact]
    public async Task A_binary_file_named_as_html_ends_failed_with_invalid_html_and_nothing_is_kept()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var document = await UploadProcessedAsync(admin, "Grafy.html", [0x3C, 0x70, 0x3E, 0x00, 0x01, 0x02]);

        Assert.Equal(("failed", "invalidHtml"), (document.Status, document.Failure));
        Assert.Empty(factory.StoredFiles());
    }

    [Fact]
    public async Task A_pdf_without_text_ends_failed_with_no_extractable_text()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var document = await UploadProcessedAsync(admin, "scan.pdf", TestPdfs.WithoutText());

        Assert.Equal(("failed", "noExtractableText"), (document.Status, document.Failure));
    }

    [Fact]
    public async Task After_processing_an_html_file_only_the_sanitized_file_is_stored()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var document = await UploadProcessedAsync(admin, "Grafy.HTM", "<h1>Grafy</h1><script>alert(1)</script><p>Graf má hrany.</p>"u8.ToArray());

        Assert.Equal("ready", document.Status);
        Assert.Equal([$"documents/{document.Id:N}.html"], factory.StoredFiles().Select(ForwardSlashes));
        var stored = await admin.GetStringAsync(FileUri(document.Id), Ct);
        Assert.DoesNotContain("<script", stored, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Encoding.UTF8.GetByteCount(stored), document.SizeBytes);
    }

    [Fact]
    public async Task A_job_queued_before_a_restart_is_processed_after_it()
    {
        var connectionString = postgres.CreateIsolatedConnectionString();
        Guid id;
        await using (var before = App(connectionString))
        {
            // The provider never answers, so the job is still running when the app stops.
            before.Embeddings.Gate = new TaskCompletionSource();
            using var admin = await LogInAsync(before);
            var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
            id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
            await before.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);
        }

        await using var after = App(connectionString);
        using var client = await LogInAsync(after);

        var document = await WaitUntilProcessedAsync(client, id);

        Assert.Equal("ready", document.Status);
        Assert.Single((await client.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(id), Ct))!);
    }

    [Fact]
    public async Task A_job_whose_worker_died_is_processed_by_another_once_its_lease_expires()
    {
        var connectionString = postgres.CreateIsolatedConnectionString();
        await using var dead = App(connectionString);
        // The provider never answers, like a worker that hangs or whose process died without giving the job back.
        dead.Embeddings.Gate = new TaskCompletionSource();
        using var admin = await LogInAsync(dead);
        var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        await dead.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);

        // Another instance over the same database, at a time after the lease of 15 minutes ran out.
        await using var other = App(connectionString);
        other.Clock.Advance(TimeSpan.FromMinutes(16));
        using var client = await LogInAsync(other);

        var document = await WaitUntilProcessedAsync(client, id);

        Assert.Equal("ready", document.Status);
        Assert.Single((await client.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(id), Ct))!);
        Assert.Contains(other.Logs.Messages, m => m.Contains($"document {id} started: Process, attempt 2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_worker_that_lost_its_lease_and_finishes_later_changes_nothing()
    {
        var connectionString = postgres.CreateIsolatedConnectionString();
        await using var stale = App(connectionString);
        // The provider hangs past the lease, so another worker takes the job over.
        stale.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var admin = await LogInAsync(stale);
        var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        await stale.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);
        await using var other = App(connectionString);
        other.Clock.Advance(TimeSpan.FromMinutes(16));
        using var client = await LogInAsync(other);
        Assert.Equal("ready", (await WaitUntilProcessedAsync(client, id)).Status);

        stale.Embeddings.Gate.SetResult();

        await LoggedAsync(stale, $"document {id} lost its lease");
        Assert.Single((await client.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(id), Ct))!);
        Assert.DoesNotContain(stale.Logs.Messages, m => m.StartsWith("Error Statnice.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_worker_that_lost_its_lease_and_fails_later_does_not_send_the_new_owners_job_back_to_the_queue()
    {
        var connectionString = postgres.CreateIsolatedConnectionString();
        await using var stale = App(connectionString);
        stale.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var admin = await LogInAsync(stale);
        var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        await stale.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);
        // The new owner is still embedding when the stale worker's attempt fails.
        await using var other = App(connectionString);
        other.Settings["Processing:Concurrency"] = "2";
        other.Settings["Processing:PollIntervalSeconds"] = "1";
        other.Clock.Advance(TimeSpan.FromMinutes(16));
        other.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = await LogInAsync(other);
        await LoggedAsync(other, $"document {id} started: Process, attempt 2");
        await other.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);

        stale.Embeddings.Failure = new HttpRequestException("OpenRouter is unavailable.");
        stale.Embeddings.Gate.SetResult();

        await LoggedAsync(stale, $"document {id} lost its lease");
        // Past the back-off the stale worker's retry would have set, with the new owner's other worker polling.
        other.Clock.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(TimeSpan.FromSeconds(3), Ct);
        other.Embeddings.Gate.SetResult();
        Assert.Equal("ready", (await WaitUntilProcessedAsync(client, id)).Status);
        Assert.DoesNotContain(other.Logs.Messages, m => m.Contains($"document {id} started: Process, attempt 3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_running_job_renews_its_lease_so_no_other_worker_takes_it()
    {
        await using var factory = new ApiFactory(postgres)
        {
            Settings = { ["Processing:Concurrency"] = "2", ["Processing:PollIntervalSeconds"] = "1" },
        };
        factory.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var admin = await LogInAsync(factory);
        var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        await factory.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);

        // Past half the lease of 15 minutes, then past its original end.
        factory.Clock.Advance(TimeSpan.FromMinutes(10));
        await LoggedAsync(factory, $"document {id} is still running; its lease was renewed", count: 1);
        factory.Clock.Advance(TimeSpan.FromMinutes(10));
        await LoggedAsync(factory, $"document {id} is still running; its lease was renewed", count: 2);
        factory.Embeddings.Gate.SetResult();

        Assert.Equal("ready", (await WaitUntilProcessedAsync(admin, id)).Status);
        Assert.Single(factory.Logs.Messages, m => m.Contains($"document {id} started", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Embedding_that_fails_once_is_retried_after_a_back_off_and_ends_ready()
    {
        await using var factory = new ApiFactory(postgres);
        factory.Embeddings.Failures.Enqueue(new HttpRequestException("OpenRouter is unavailable."));
        using var admin = await LogInAsync(factory);
        var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;

        await LoggedAsync(factory, $"document {id} failed and goes back to the queue: Process, attempt 1, EmbeddingFailed");
        Assert.Equal("processing", (await AdminDocumentAsync(admin, id)).Status);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));

        var document = await WaitUntilProcessedAsync(admin, id);
        Assert.Equal(("ready", (string?)null), (document.Status, document.Failure));
        Assert.Single((await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(id), Ct))!);
    }

    [Fact]
    public async Task A_word_file_is_retried_while_gotenberg_is_unreachable_and_then_ends_failed_with_conversion_failed()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx([[(12, "A graph has vertices and edges.")]]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;

        // Back-off doubles: 30 s after the first attempt, 60 s after the second; the third is the last.
        await LoggedAsync(factory, $"document {id} failed and goes back to the queue: Process, attempt 1, ConversionFailed");
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        await LoggedAsync(factory, $"document {id} failed and goes back to the queue: Process, attempt 2, ConversionFailed");
        Assert.Equal("processing", (await AdminDocumentAsync(admin, id)).Status);
        factory.Clock.Advance(TimeSpan.FromSeconds(60));

        var document = await WaitUntilProcessedAsync(admin, id);
        Assert.Equal(("failed", "conversionFailed"), (document.Status, document.Failure));
        Assert.Equal(3, factory.Logs.Messages.Count(m => m.Contains($"document {id} started", StringComparison.Ordinal)));
        Assert.Empty(factory.StoredFiles());
    }

    [Fact]
    public async Task A_pdf_without_text_is_not_retried()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var document = await UploadProcessedAsync(admin, "scan.pdf", TestPdfs.WithoutText());

        Assert.Equal(("failed", "noExtractableText"), (document.Status, document.Failure));
        Assert.Single(factory.Logs.Messages, m => m.Contains($"document {document.Id} started", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Messages, m => m.Contains("goes back to the queue", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Each_job_is_logged_with_its_id_document_kind_and_outcome_but_never_the_documents_text()
    {
        const string text = "Confidential coursework about spanning trees.";
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var document = await UploadProcessedAsync(admin, "Stromy.pdf", TestPdfs.WithText([(12, text)]));

        // The document is saved ready just before its job is completed and logged as finished.
        var finished = await LoggedAsync(factory, $"document {document.Id} finished: Process, Ready");
        Assert.StartsWith("Information ", finished, StringComparison.Ordinal);
        Assert.Contains(factory.Logs.Messages, m => m.Contains($"document {document.Id} started: Process, attempt 1", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Messages, m => m.Contains("spanning", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(_storagePath))
        {
            Directory.Delete(_storagePath, recursive: true);
        }
    }

    /// <summary>The app over the given database and this test's storage folder, so a second one sees the first one's files.</summary>
    private ApiFactory App(string connectionString)
    {
        var factory = new ApiFactory(connectionString);
        factory.Settings["Storage:Path"] = _storagePath;
        return factory;
    }

    private static async Task<AdminDocumentBody> AdminDocumentAsync(HttpClient admin, Guid id) =>
        (await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!.Single(d => d.Id == id);

    private static string ForwardSlashes(string path) => path.Replace('\\', '/');
}
