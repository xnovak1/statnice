using System.Net;
using System.Net.Http.Json;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>
/// Outdated documents (ADR-0002): after the embedding model, chunk length or chunk overlap changes, the
/// documents processed with the old settings are flagged, logged at startup and re-indexed by the admin.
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

        Assert.Equal(HttpStatusCode.OK, reindex.StatusCode);
        Assert.Equal(new ReindexBody(Reindexed: 1, Failed: 0), await reindex.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        var document = await AdminDocumentAsync(client, old);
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
            id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
            stored = await admin.GetStringAsync(FileUri(id), Ct);
        }

        await using var after = App(("Chunking:Length", "3"), ("Chunking:Overlap", "0"));
        using var client = await LogInAsync(after);

        var reindex = await client.PostAsync(ReindexUri, content: null, Ct);

        Assert.Equal(new ReindexBody(Reindexed: 1, Failed: 0), await reindex.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        Assert.Equal(("ready", 3), ((await AdminDocumentAsync(client, id)).Status, (await AdminDocumentAsync(client, id)).ProcessedWith!.ChunkLength));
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

        Assert.Equal(HttpStatusCode.OK, reindex.StatusCode);
        Assert.Equal(new ReindexBody(Reindexed: 1, Failed: 1), await reindex.Content.ReadFromJsonAsync<ReindexBody>(Ct));
        var failed = await AdminDocumentAsync(client, lost);
        Assert.Equal(("failed", "fileUnavailable", false), (failed.Status, failed.Failure, failed.Outdated));
        Assert.Null(failed.ProcessedWith);
        Assert.Empty(await ChunksAsync(client, lost));
        var reindexed = await AdminDocumentAsync(client, kept);
        Assert.Equal(("ready", false), (reindexed.Status, reindexed.Outdated));
        Assert.Equal(256, reindexed.ProcessedWith!.ChunkLength);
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

    private sealed record ReindexBody(int Reindexed, int Failed);

    private static async Task<List<ChunkBody>> ChunksAsync(HttpClient admin, Guid id) =>
        (await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(id), Ct))!;

    private static bool IsOutdatedWarning(string message) =>
        message.StartsWith("Warning ", StringComparison.Ordinal) && message.Contains("outdated", StringComparison.Ordinal);

    private static async Task<Guid> UploadedAsync(HttpClient admin, string fileName, string text)
    {
        var upload = await UploadAsync(admin, fileName, TestPdfs.WithText([(12, text)]));
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal("ready", document!.Status);
        return document.Id;
    }

    private static async Task<AdminDocumentBody> AdminDocumentAsync(HttpClient admin, Guid id) =>
        (await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!.Single(d => d.Id == id);
}
