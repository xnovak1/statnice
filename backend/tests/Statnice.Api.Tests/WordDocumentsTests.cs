using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>Word uploads (F2), converted to PDF by a real Gotenberg container.</summary>
public sealed class WordDocumentsTests(PostgresFixture postgres, GotenbergFixture gotenberg) : IClassFixture<GotenbergFixture>
{
    private static readonly (double, string)[][] GraphsPages =
    [
        [(20, "Graphs"), (12, "A graph is a set of vertices joined by edges.")],
        [(20, "Trees"), (12, "A tree is a connected graph without cycles.")],
    ];

    private ApiFactory CreateFactory() => new(postgres) { Settings = { ["Gotenberg:BaseUrl"] = gotenberg.BaseUrl } };

    [Fact]
    public async Task An_uploaded_docx_ends_ready_with_its_chunks_on_the_pages_of_the_converted_pdf()
    {
        await using var factory = CreateFactory();
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx(GraphsPages));

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal(("Grafy.docx", "ready", (string?)null), (document!.Name, document.Status, document.Failure));
        var chunks = (await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(document.Id), Ct))!;
        Assert.Equal(
            ["Graphs\n\nA graph is a set of vertices joined by edges.", "Trees\n\nA tree is a connected graph without cycles."],
            chunks.Select(c => c.Text));
        Assert.Equal([1, 2], chunks.Select(c => c.Page));
        Assert.All(chunks, c => Assert.NotEmpty(c.Regions));
    }

    [Fact]
    public async Task A_converted_doc_records_word_as_its_original_format_and_visitors_download_the_pdf()
    {
        await using var factory = CreateFactory();
        using var admin = await LogInAsync(factory);

        var document = await (await UploadAsync(admin, "Grafy.doc", TestWordDocuments.GraphsDoc()))
            .Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);

        Assert.Equal(("ready", "word", "pdf"), (document!.Status, document.OriginalFormat, document.Format));
        using var visitor = factory.CreateBrowserClient();
        var listed = await visitor.GetFromJsonAsync<List<DocumentBody>>(DocumentsUri, Ct);
        Assert.Equal([new DocumentBody(document.Id, "Grafy.doc", "word", "pdf", "ready")], listed);

        var download = await visitor.GetAsync(FileUri(document.Id), Ct);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Grafy.pdf", download.Content.Headers.ContentDisposition?.FileNameStar);
        var pdf = await download.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal("%PDF-"u8.ToArray(), pdf[..5]);
        var admins = Assert.Single((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.Equal(pdf.Length, admins.SizeBytes);
    }

    [Theory]
    [InlineData("broken.docx")]
    [InlineData("broken.DOC")]
    public async Task A_corrupt_word_file_is_rejected_and_nothing_is_stored(string fileName)
    {
        await using var factory = CreateFactory();
        using var admin = await LogInAsync(factory);
        var docx = TestWordDocuments.Docx(GraphsPages);

        // A Word file cut off halfway: its zip (or compound file) structure is broken.
        var upload = await UploadAsync(admin, fileName, fileName.EndsWith(".docx", StringComparison.Ordinal)
            ? docx[..(docx.Length / 2)]
            : TestWordDocuments.GraphsDoc()[..512]);

        await AssertRejectedAsync(upload, HttpStatusCode.BadRequest, "invalidWord");
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Fact]
    public async Task A_word_file_is_rejected_when_gotenberg_cannot_convert_it()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Gotenberg:BaseUrl"] = ApiFactory.UnreachableGotenberg } };
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx(GraphsPages));

        await AssertRejectedAsync(upload, HttpStatusCode.ServiceUnavailable, "conversionFailed");
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
    }

    [Fact]
    public async Task A_word_file_is_rejected_when_gotenberg_does_not_answer_in_time()
    {
        // Accepts the connection and never answers, like a hung Gotenberg.
        using var hungGotenberg = new TcpListener(IPAddress.Loopback, 0);
        hungGotenberg.Start();
        await using var factory = new ApiFactory(postgres)
        {
            Settings =
            {
                ["Gotenberg:BaseUrl"] = $"http://127.0.0.1:{((IPEndPoint)hungGotenberg.LocalEndpoint).Port}",
                ["Gotenberg:TimeoutSeconds"] = "1",
            },
        };
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx(GraphsPages));

        await AssertRejectedAsync(upload, HttpStatusCode.ServiceUnavailable, "conversionFailed");
    }
}
