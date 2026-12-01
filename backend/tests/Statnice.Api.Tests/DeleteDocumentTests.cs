using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>The admin deletes a document (F2): its file and chunks go, so the chatbot never cites it again.</summary>
public sealed class DeleteDocumentTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Visitors_cannot_delete_a_document()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var document = await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
        using var visitor = factory.CreateBrowserClient();

        var delete = await visitor.DeleteAsync(AdminDocumentUri(document), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, delete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync(DocumentUri(document), Ct)).StatusCode);
        Assert.Single(factory.StoredFiles());
    }

    [Fact]
    public async Task A_deleted_document_is_gone_with_its_file_and_its_details_and_file_are_not_found()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var deleted = await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
        var kept = await UploadedAsync(admin, "Matice.pdf", "A matrix is a rectangular array of numbers.");
        Assert.Equal(2, factory.StoredFiles().Count);

        var delete = await admin.DeleteAsync(AdminDocumentUri(deleted), Ct);

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        var remaining = await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct);
        Assert.Equal([kept], remaining!.Select(d => d.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(ChunksUri(deleted), Ct)).StatusCode);
        Assert.Single(factory.StoredFiles());

        using var visitor = factory.CreateBrowserClient();
        await AssertRejectedAsync(await visitor.GetAsync(DocumentUri(deleted), Ct), HttpStatusCode.NotFound, "documentNotFound");
        await AssertRejectedAsync(await visitor.GetAsync(FileUri(deleted), Ct), HttpStatusCode.NotFound, "documentNotFound");
    }

    [Fact]
    public async Task Deleting_a_document_that_does_not_exist_returns_404()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var delete = await admin.DeleteAsync(AdminDocumentUri(Guid.NewGuid()), Ct);

        await AssertRejectedAsync(delete, HttpStatusCode.NotFound, "documentNotFound");
    }

    [Fact]
    public async Task A_question_that_retrieved_a_deleted_document_no_longer_retrieves_or_cites_it()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Retrieval:TopK"] = "1" } };
        using var admin = await LogInAsync(factory);
        var graphs = await UploadedAsync(admin, "Grafy.pdf", "A graph has vertices and edges.");
        var matrices = await UploadedAsync(admin, "Matice.pdf", "A matrix is a rectangular array of numbers.");
        factory.Chat.Answer = ["Vertices and edges [1]."];
        using var visitor = factory.CreateBrowserClient();
        const string question = "graph has vertices and edges";
        Assert.Equal([graphs], await CitedDocumentsAsync(visitor, question));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(AdminDocumentUri(graphs), Ct)).StatusCode);

        Assert.Equal([matrices], await CitedDocumentsAsync(visitor, question));
        var sources = factory.Chat.Prompts.Last()[1].Text.Split("<question>")[0];
        Assert.Contains("Matice.pdf", sources, StringComparison.Ordinal);
        Assert.DoesNotContain("Grafy.pdf", sources, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_a_document_whose_job_is_running_leaves_no_files_and_the_job_does_nothing()
    {
        await using var factory = new ApiFactory(postgres);
        factory.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var admin = await LogInAsync(factory);
        var upload = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        // The job has stored the canonical file and is embedding it.
        await factory.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(AdminDocumentUri(id), Ct)).StatusCode);
        factory.Embeddings.Gate.SetResult();

        await LoggedAsync(factory, $"document {id} finished: Process, documentDeleted");
        Assert.Empty(factory.StoredFiles());
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.DoesNotContain(factory.Logs.Messages, m => m.StartsWith("Error Statnice.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_a_document_while_its_job_converts_it_removes_the_file_the_job_stores_afterwards()
    {
        var converter = new GatedPdfConverter(TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        await using var app = new ApiFactory(postgres);
        await using var factory = converter.In(app);
        using var admin = await GatedPdfConverter.LogInAsync(factory);
        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        await converter.Called.Task.WaitAsync(ProcessingTimeout, Ct);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(AdminDocumentUri(id), Ct)).StatusCode);
        // The job stores the converted PDF only now, after the delete removed the document's files.
        converter.Gate.SetResult();

        await LoggedAsync(app, $"document {id} finished: Process, documentDeleted");
        Assert.Empty(app.StoredFiles());
    }

    [Fact]
    public async Task Deleting_a_document_whose_job_is_still_queued_removes_the_job_and_the_staged_file()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Processing:Concurrency"] = "1" } };
        factory.Embeddings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var admin = await LogInAsync(factory);
        var running = await UploadAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        await factory.Embeddings.Called.Task.WaitAsync(ProcessingTimeout, Ct);
        // The only worker is busy, so this job waits in the queue.
        var queued = (await (await UploadAsync(admin, "Matice.pdf", TestPdfs.WithText([(12, "A matrix is an array.")])))
            .Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        Assert.Contains($"staging/{queued:N}.pdf", factory.StoredFiles().Select(ForwardSlashes));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(AdminDocumentUri(queued), Ct)).StatusCode);

        Assert.DoesNotContain(factory.StoredFiles(), f => f.Contains($"{queued:N}", StringComparison.Ordinal));
        factory.Embeddings.Gate.SetResult();
        var kept = await ProcessedAsync(admin, running);
        Assert.Equal("ready", kept.Status);
        Assert.Equal([$"documents/{kept.Id:N}.pdf"], factory.StoredFiles().Select(ForwardSlashes));
        Assert.Equal([kept.Id], (await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!.Select(d => d.Id));
        Assert.DoesNotContain(factory.Logs.Messages, m => m.Contains($"document {queued} started", StringComparison.Ordinal));
    }

    private static async Task<List<Guid>> CitedDocumentsAsync(HttpClient client, string question)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/chat", UriKind.Relative))
        {
            Content = JsonContent.Create(new { question, captcha = await CaptchaApi.SolveAsync(client) }),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        var events = await ServerSentEvents.ReadAllAsync(await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct), Ct);
        return events.Single(e => e.Type == "citations").Data.GetProperty("citations").EnumerateArray()
            .Select(c => c.GetProperty("documentId").GetGuid())
            .ToList();
    }

    private static async Task<Guid> UploadedAsync(HttpClient admin, string fileName, string text)
    {
        var upload = await UploadAsync(admin, fileName, TestPdfs.WithText([(12, text)]));
        var document = await ProcessedAsync(admin, upload);
        Assert.Equal("ready", document.Status);
        return document.Id;
    }
    /// <summary>Waits until the app has logged a message containing <paramref name="text"/>.</summary>
    private static async Task LoggedAsync(ApiFactory factory, string text)
    {
        var deadline = DateTime.UtcNow + ProcessingTimeout;
        while (!factory.Logs.Messages.Any(m => m.Contains(text, StringComparison.Ordinal)))
        {
            Assert.True(DateTime.UtcNow < deadline, $"Nothing containing \"{text}\" was logged within {ProcessingTimeout}.");
            await Task.Delay(TimeSpan.FromMilliseconds(20), Ct);
        }
    }

    private static string ForwardSlashes(string path) => path.Replace('\\', '/');
}
