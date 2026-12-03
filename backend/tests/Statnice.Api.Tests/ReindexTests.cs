using System.Net;
using System.Net.Http.Json;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>
/// Outdated documents (ADR-0002): after the embedding model, chunk length or chunk overlap changes, the
/// documents processed with the old settings are flagged, logged at startup and re-indexed by the admin through
/// the processing queue (L3): the request queues a re-index job per outdated document and the worker rebuilds it.
/// Each test runs the app twice over the same database and file storage, before and after the change.
/// </summary>
public sealed class ReindexTests(PostgresFixture postgres) : IDisposable
{
    private readonly string _connectionString = postgres.CreateIsolatedConnectionString();

    private readonly string _storagePath = Path.Combine(Path.GetTempPath(), $"statnice-reindex-{Guid.NewGuid():N}");

    [Theory]
    [InlineData("Chunking:Length", "256")]
    [InlineData("Chunking:Overlap", "32")]
    [InlineData("OpenRouter:EmbeddingModel", "test/other-embedding-model")]
    public async Task After_a_settings_change_the_documents_processed_with_the_old_settings_are_outdated(string key, string value)
    {
        Guid old;
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            old = await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
            Assert.False((await AdminDocumentAsync(admin, old)).Outdated);
        }

        await using var after = App((key, value));
        using var client = await LogInAsync(after);
        var current = await UploadedAsync(client, "Matice.pdf", "A matrix is a rectangular array of numbers.");

        Assert.True((await AdminDocumentAsync(client, old)).Outdated);
        Assert.False((await AdminDocumentAsync(client, current)).Outdated);
    }

    [Fact]
    public async Task Startup_warns_with_the_number_of_outdated_documents()
    {
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
            await UploadedAsync(admin, "Matice.pdf", "A matrix is a rectangular array of numbers.");
            Assert.DoesNotContain(before.Logs.Messages, IsOutdatedWarning);
        }

        await using var after = App(("Chunking:Length", "256"));
        after.CreateClient().Dispose();

        var warning = Assert.Single(after.Logs.Messages, IsOutdatedWarning);
        Assert.Contains("2 documents", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_does_not_warn_when_no_document_is_outdated()
    {
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
        }

        await using var after = App();
        after.CreateClient().Dispose();

        Assert.DoesNotContain(after.Logs.Messages, IsOutdatedWarning);
    }

    [Fact]
    public async Task Visitors_cannot_re_index()
    {
        await using var app = App();
        using var visitor = app.CreateBrowserClient();

        var reindex = await visitor.PostAsync(ReindexUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, reindex.StatusCode);
    }

    [Fact]
    public async Task Re_indexing_rebuilds_the_outdated_documents_with_the_current_settings_and_leaves_the_others()
    {
        const string longText = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen";
        Guid old;
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            old = await UploadedAsync(admin, "Grafy.pdf", longText);
            Assert.Single(await ChunksAsync(admin, old));
        }

        await using var after = App(("OpenRouter:EmbeddingModel", "test/other-embedding-model"), ("Chunking:Length", "4"), ("Chunking:Overlap", "0"));
        using var client = await LogInAsync(after);
        var current = await UploadedAsync(client, "Matice.pdf", "A matrix is a rectangular array of numbers.");
        var embeddedBefore = after.Embeddings.Inputs.Count;

        var reindex = await client.PostAsync(ReindexUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.Accepted, reindex.StatusCode);
        Assert.Equal(new ReindexBody(Queued: 1), await reindex.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        var document = await WaitUntilProcessedAsync(client, old);
        Assert.Equal("ready", document.Status);
        Assert.False(document.Outdated);
        Assert.Equal(new ProcessingSettingsBody("test/other-embedding-model", 4, 0), document.ProcessedWith);
        var chunks = await ChunksAsync(client, old);
        Assert.True(chunks.Count > 1, $"Expected the text in several chunks of 4 tokens, got {chunks.Count}.");
        Assert.Equal(longText, string.Join(' ', chunks.Select(c => c.Text)));
        Assert.Equal(chunks.Select(c => c.Text), after.Embeddings.Inputs.Skip(embeddedBefore));
        Assert.False((await AdminDocumentAsync(client, current)).Outdated);
    }

    [Fact]
    public async Task Re_indexing_an_html_document_keeps_its_chunks_pointing_to_the_elements_of_the_stored_file()
    {
        const string html = "<h1>Grafy</h1><p>Graf má vrcholy a hrany.</p><h2>Stromy</h2><p>Strom je souvislý graf bez cyklů.</p>";
        Guid id;
        string stored;
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            var upload = await UploadAsync(admin, "Grafy.html", System.Text.Encoding.UTF8.GetBytes(html));
            id = (await ProcessedAsync(admin, upload)).Id;
            stored = await admin.GetStringAsync(FileUri(id), Ct);
        }

        await using var after = App(("Chunking:Length", "3"), ("Chunking:Overlap", "0"));
        using var client = await LogInAsync(after);

        var reindex = await client.PostAsync(ReindexUri, content: null, Ct);

        Assert.Equal(new ReindexBody(Queued: 1), await reindex.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        var reindexed = await WaitUntilProcessedAsync(client, id);
        Assert.Equal(("ready", 3), (reindexed.Status, reindexed.ProcessedWith!.ChunkLength));
        Assert.Equal(stored, await client.GetStringAsync(FileUri(id), Ct));
        var parsed = await new AngleSharp.Html.Parser.HtmlParser().ParseDocumentAsync(stored, Ct);
        var chunks = await ChunksAsync(client, id);
        Assert.True(chunks.Count > 2, $"Expected the text in more chunks of 3 tokens, got {chunks.Count}.");
        Assert.All(chunks, chunk =>
        {
            var anchored = string.Join(' ', chunk.Anchors!.Select(a => parsed.QuerySelector($"[data-anchor=\"{a}\"]")!.TextContent));
            Assert.All(chunk.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), word => Assert.Contains(word, anchored, StringComparison.Ordinal));
        });
    }

    [Fact]
    public async Task A_document_that_fails_re_indexing_ends_failed_and_the_others_are_still_re_indexed()
    {
        Guid lost;
        Guid kept;
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            lost = await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
            kept = await UploadedAsync(admin, "Matice.pdf", "A matrix is a rectangular array of numbers.");
        }

        File.Delete(Directory.EnumerateFiles(_storagePath, $"{lost:N}.*", SearchOption.AllDirectories).Single());
        await using var after = App(("Chunking:Length", "256"));
        using var client = await LogInAsync(after);

        var reindex = await client.PostAsync(ReindexUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.Accepted, reindex.StatusCode);
        Assert.Equal(new ReindexBody(Queued: 2), await reindex.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        var failed = await WaitUntilProcessedAsync(client, lost);
        Assert.Equal(("failed", "fileUnavailable", false), (failed.Status, failed.Failure, failed.Outdated));
        Assert.Null(failed.ProcessedWith);
        Assert.Empty(await ChunksAsync(client, lost));
        var reindexed = await WaitUntilProcessedAsync(client, kept);
        Assert.Equal(("ready", false), (reindexed.Status, reindexed.Outdated));
        Assert.Equal(256, reindexed.ProcessedWith!.ChunkLength);
    }

    [Fact]
    public async Task Re_indexed_documents_are_processing_and_answers_and_the_viewer_use_their_old_chunks_and_file_until_the_job_replaces_them()
    {
        const string text = "A graph has vertices and edges joined in pairs.";
        Guid id;
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            id = await UploadedAsync(admin, "Grafy.pdf", text);
        }

        await using var after = App(("Chunking:Length", "4"), ("Chunking:Overlap", "0"));
        // Holds the re-index job while it embeds the document's new chunks; the question is still embedded.
        after.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        after.Embeddings.Gated = value => value.StartsWith("A graph", StringComparison.Ordinal);
        using var client = await LogInAsync(after);

        var reindex = await client.PostAsync(ReindexUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.Accepted, reindex.StatusCode);
        await after.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);
        Assert.Equal("processing", (await AdminDocumentAsync(client, id)).Status);
        var answer = await AskAsync(client, "Which graph has vertices?");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        await answer.Content.ReadAsStringAsync(Ct);
        var prompt = string.Join("\n", after.Chat.Prompt.Select(m => m.Text));
        Assert.Contains(text, prompt, StringComparison.Ordinal);
        // Its stored file is still the document's file, so citations of the old chunks open and download it.
        using var visitor = after.CreateBrowserClient();
        var details = await visitor.GetFromJsonAsync<DocumentDetailsBody>(DocumentUri(id), Ct);
        Assert.Equal(("processing", true), (details!.Status, details.FileAvailable));
        var download = await visitor.GetAsync(FileUri(id), Ct);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);

        after.Embeddings.Gate.SetResult();
        Assert.Equal("ready", (await WaitUntilProcessedAsync(client, id)).Status);
        Assert.True((await ChunksAsync(client, id)).Count > 1);
    }

    [Fact]
    public async Task Deleting_a_document_while_it_is_re_indexed_makes_the_job_do_nothing()
    {
        Guid id;
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            id = await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
        }

        await using var after = App(("Chunking:Length", "256"));
        after.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = await LogInAsync(after);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(ReindexUri, content: null, Ct)).StatusCode);
        // The job has read the stored file and is embedding its new chunks.
        await after.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(AdminDocumentUri(id), Ct)).StatusCode);
        after.Embeddings.Gate.SetResult();

        await LoggedAsync(after, $"document {id} finished: Reindex, documentDeleted");
        Assert.Empty((await client.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.DoesNotContain(after.Logs.Messages, m => m.StartsWith("Error Statnice.", StringComparison.Ordinal));
        Assert.DoesNotContain(after.Logs.Messages, m => m.Contains("goes back to the queue", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Re_indexing_again_before_the_jobs_ran_queues_nothing_more()
    {
        Guid id;
        await using (var before = App())
        {
            using var admin = await LogInAsync(before);
            id = await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
        }

        await using var after = App(("Chunking:Length", "256"));
        after.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = await LogInAsync(after);

        var first = await client.PostAsync(ReindexUri, content: null, Ct);
        var second = await client.PostAsync(ReindexUri, content: null, Ct);

        Assert.Equal(new ReindexBody(Queued: 1), await first.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        Assert.Equal(new ReindexBody(Queued: 0), await second.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        after.Embeddings.Gate.SetResult();
        var reindexed = await WaitUntilProcessedAsync(client, id);
        Assert.Equal(("ready", 256), (reindexed.Status, reindexed.ProcessedWith!.ChunkLength));
    }

    public void Dispose()
    {
        if (Directory.Exists(_storagePath))
        {
            Directory.Delete(_storagePath, recursive: true);
        }
    }

    /// <summary>
    /// The app over this test's database and storage. The embedding model is the fake generator's, so a
    /// changed <c>OpenRouter:EmbeddingModel</c> is given to the generator instead.
    /// </summary>
    private ApiFactory App(params (string Key, string? Value)[] settings)
    {
        var model = settings.FirstOrDefault(s => s.Key == "OpenRouter:EmbeddingModel").Value ?? ApiFactory.EmbeddingModel;
        var factory = new ApiFactory(_connectionString) { Embeddings = new FakeEmbeddingGenerator(model) };
        factory.Settings["Storage:Path"] = _storagePath;
        foreach (var (key, value) in settings)
        {
            factory.Settings[key] = value;
        }

        return factory;
    }

    private static readonly Uri ReindexUri = new("/api/admin/documents/reindex", UriKind.Relative);

    private sealed record ReindexBody(int Queued);

    private static async Task<List<ChunkBody>> ChunksAsync(HttpClient admin, Guid id) =>
        (await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(id), Ct))!;

    private static async Task<HttpResponseMessage> AskAsync(HttpClient client, string question)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/chat", UriKind.Relative))
        {
            Content = JsonContent.Create(new { question, captcha = await CaptchaApi.SolveAsync(client) }),
        };
        return await client.SendAsync(request, Ct);
    }

    private static bool IsOutdatedWarning(string message) =>
        message.StartsWith("Warning ", StringComparison.Ordinal) && message.Contains("outdated", StringComparison.Ordinal);

    private static async Task<Guid> UploadedAsync(HttpClient admin, string fileName, string text)
    {
        var document = await UploadProcessedAsync(admin, fileName, TestPdfs.WithText([(12, text)]));
        Assert.Equal("ready", document.Status);
        return document.Id;
    }

    private static async Task<AdminDocumentBody> AdminDocumentAsync(HttpClient admin, Guid id) =>
        (await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!.Single(d => d.Id == id);
}
