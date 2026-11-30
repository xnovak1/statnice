using System.Net;
using System.Net.Http.Json;
using static Statnice.Api.Tests.DocumentApi;
using static Statnice.Api.Tests.TopicApi;

namespace Statnice.Api.Tests;

/// <summary>Documents belong to zero or more exam topics (F6) and the document list is filtered by one (F3).</summary>
public sealed class DocumentTopicsTests(PostgresFixture postgres)
{
    private static byte[] Pdf(string text = "Some text.") => TestPdfs.WithText([(12, text)]);

    [Fact]
    public async Task Topics_assigned_at_upload_are_shown_to_the_admin_and_visitors_ordered_by_name()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        var algebra = await CreatedTopicAsync(admin, "Algebra");
        await CreatedTopicAsync(admin, "Logika");

        var upload = await UploadAsync(admin, "notes.pdf", Pdf(), grafy.Id.ToString(), algebra.Id.ToString());

        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<DocumentTopicsBody>(Ct);
        Assert.Equal([algebra, grafy], document!.Topics);
        Assert.Equal([algebra, grafy], Assert.Single((await admin.GetFromJsonAsync<List<DocumentTopicsBody>>(AdminDocumentsUri, Ct))!).Topics);
        using var visitor = factory.CreateBrowserClient();
        Assert.Equal([algebra, grafy], Assert.Single((await visitor.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!).Topics);
    }

    [Fact]
    public async Task A_document_can_have_no_topics()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        await CreatedTopicAsync(admin, "Grafy");

        var document = await (await UploadAsync(admin, "notes.pdf", Pdf())).Content.ReadFromJsonAsync<DocumentTopicsBody>(Ct);

        Assert.Empty(document!.Topics);
        Assert.Empty(Assert.Single((await admin.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!).Topics);
    }

    [Theory]
    [InlineData("0198c3a4-0000-7000-8000-000000000001")]
    [InlineData("not-a-guid")]
    public async Task An_upload_with_a_topic_that_does_not_exist_is_rejected_and_nothing_is_stored(string topicId)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");

        var upload = await UploadAsync(admin, "notes.pdf", Pdf(), grafy.Id.ToString(), topicId);

        await AssertRejectedAsync(upload, HttpStatusCode.BadRequest, "unknownTopic");
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Fact]
    public async Task The_admin_changes_a_documents_topics_afterwards()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        var algebra = await CreatedTopicAsync(admin, "Algebra");
        var logika = await CreatedTopicAsync(admin, "Logika");
        var document = await UploadedAsync(admin, grafy.Id, algebra.Id);

        var changed = await SetDocumentTopicsAsync(admin, document.Id, logika.Id, grafy.Id);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var body = await changed.Content.ReadFromJsonAsync<AdminDocumentTopicsBody>(Ct);
        Assert.Equal((document.Id, "ready"), (body!.Id, body.Status));
        Assert.Equal([grafy, logika], body.Topics);
        Assert.Equal([grafy, logika], Assert.Single((await admin.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!).Topics);

        Assert.Equal(HttpStatusCode.OK, (await SetDocumentTopicsAsync(admin, document.Id)).StatusCode);
        Assert.Empty(Assert.Single((await admin.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!).Topics);
    }

    [Fact]
    public async Task Changing_the_topics_to_one_that_does_not_exist_is_rejected_and_keeps_the_old_ones()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        var document = await UploadedAsync(admin, grafy.Id);

        var changed = await SetDocumentTopicsAsync(admin, document.Id, Guid.NewGuid());

        await AssertRejectedAsync(changed, HttpStatusCode.BadRequest, "unknownTopic");
        Assert.Equal([grafy], Assert.Single((await admin.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!).Topics);
    }

    [Fact]
    public async Task Changing_the_topics_of_a_document_that_does_not_exist_returns_404()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        Assert.Equal(HttpStatusCode.NotFound, (await SetDocumentTopicsAsync(admin, Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task Visitors_cannot_change_a_documents_topics()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        var document = await UploadedAsync(admin);
        using var visitor = factory.CreateBrowserClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await SetDocumentTopicsAsync(visitor, document.Id, grafy.Id)).StatusCode);
        Assert.Empty(Assert.Single((await visitor.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!).Topics);
    }

    [Fact]
    public async Task Deleting_a_topic_removes_only_its_links_and_the_documents_keep_their_chunks()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        var algebra = await CreatedTopicAsync(admin, "Algebra");
        var document = await UploadedAsync(admin, grafy.Id, algebra.Id);
        var chunks = (await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(document.Id), Ct))!;

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(AdminTopicUri(grafy.Id), Ct)).StatusCode);

        var listed = Assert.Single((await admin.GetFromJsonAsync<List<AdminDocumentTopicsBody>>(AdminDocumentsUri, Ct))!);
        Assert.Equal((document.Id, "ready"), (listed.Id, listed.Status));
        Assert.Equal([algebra], listed.Topics);
        var chunksAfter = await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(document.Id), Ct);
        Assert.NotEmpty(chunks);
        Assert.Equal(chunks.Select(c => c.Text), chunksAfter!.Select(c => c.Text));
    }

    [Fact]
    public async Task Renaming_a_topic_renames_it_on_its_documents()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        await UploadedAsync(admin, grafy.Id);

        await RenameTopicAsync(admin, grafy.Id, "Teorie grafů");

        Assert.Equal(
            [grafy with { Name = "Teorie grafů" }],
            Assert.Single((await admin.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!).Topics);
    }

    [Fact]
    public async Task Visitors_filter_the_document_list_by_one_topic()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        var algebra = await CreatedTopicAsync(admin, "Algebra");
        var logika = await CreatedTopicAsync(admin, "Logika");
        var both = await UploadedAsync(admin, grafy.Id, algebra.Id);
        var onlyAlgebra = await UploadedAsync(admin, algebra.Id);
        await UploadedAsync(admin);
        using var visitor = factory.CreateBrowserClient();

        var withAlgebra = (await visitor.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsWithTopicUri(algebra.Id), Ct))!;
        var withGrafy = (await visitor.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsWithTopicUri(grafy.Id), Ct))!;

        Assert.Equal([onlyAlgebra.Id, both.Id], withAlgebra.Select(d => d.Id));
        Assert.Equal([algebra, grafy], withAlgebra[1].Topics);
        Assert.Equal([both.Id], withGrafy.Select(d => d.Id));
        Assert.Empty((await visitor.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsWithTopicUri(logika.Id), Ct))!);
        Assert.Equal(3, (await visitor.GetFromJsonAsync<List<DocumentTopicsBody>>(DocumentsUri, Ct))!.Count);
    }

    private static async Task<DocumentTopicsBody> UploadedAsync(HttpClient admin, params Guid[] topicIds)
    {
        var document = await UploadProcessedAsync(admin, "notes.pdf", Pdf(), topicIds.Select(id => id.ToString()));
        Assert.Equal("ready", document.Status);
        return (await admin.GetFromJsonAsync<List<DocumentTopicsBody>>(AdminDocumentsUri, Ct))!.Single(d => d.Id == document.Id);
    }

    private sealed record DocumentTopicsBody(Guid Id, List<TopicBody> Topics);

    private sealed record AdminDocumentTopicsBody(Guid Id, string Status, List<TopicBody> Topics);
}
