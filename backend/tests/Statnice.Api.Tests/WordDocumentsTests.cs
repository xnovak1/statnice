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
    public async Task An_uploaded_docx_ends_ready_with_its_chunks_on_the_pages_of_the_converted_pdf_which_is_the_only_file_kept()
    {
        await using var factory = CreateFactory();
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx(GraphsPages));
        var document = await ProcessedAsync(admin, upload);
        Assert.Equal(("Grafy.docx", "ready", (string?)null), (document!.Name, document.Status, document.Failure));
        var chunks = (await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(document.Id), Ct))!;
        Assert.Equal(
            ["Graphs\n\nA graph is a set of vertices joined by edges.", "Trees\n\nA tree is a connected graph without cycles."],
            chunks.Select(c => c.Text));
        Assert.Equal([1, 2], chunks.Select(c => c.Page));
        Assert.All(chunks, c => Assert.NotEmpty(c.Regions));
        Assert.Equal([$"documents/{document.Id:N}.pdf"], factory.StoredFiles().Select(f => f.Replace('\\', '/')));
    }

    [Fact]
    public async Task A_converted_doc_records_word_as_its_original_format_and_visitors_download_the_pdf()
    {
        await using var factory = CreateFactory();
        using var admin = await LogInAsync(factory);

        var document = await UploadProcessedAsync(admin, "Grafy.doc", TestWordDocuments.GraphsDoc());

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
    public async Task A_corrupt_word_file_ends_failed_with_invalid_word_and_nothing_is_stored(string fileName)
    {
        await using var factory = CreateFactory();
        using var admin = await LogInAsync(factory);
        var docx = TestWordDocuments.Docx(GraphsPages);

        // A Word file cut off halfway: its zip (or compound file) structure is broken.
        var upload = await UploadAsync(admin, fileName, fileName.EndsWith(".docx", StringComparison.Ordinal)
            ? docx[..(docx.Length / 2)]
            : TestWordDocuments.GraphsDoc()[..512]);

        var document = await ProcessedAsync(admin, upload);
        Assert.Equal(("failed", "invalidWord"), (document.Status, document.Failure));
        Assert.Empty(factory.StoredFiles());
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Fact]
    public async Task A_word_file_ends_failed_with_conversion_failed_when_gotenberg_cannot_convert_it()
    {
        // Retrying is covered by AsyncProcessingTests.
        await using var factory = new ApiFactory(postgres)
        {
            Settings = { ["Gotenberg:BaseUrl"] = ApiFactory.UnreachableGotenberg, ["Processing:MaxAttempts"] = "1" },
        };
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx(GraphsPages));

        var document = await ProcessedAsync(admin, upload);
        Assert.Equal(("failed", "conversionFailed"), (document.Status, document.Failure));
        Assert.Empty(factory.StoredFiles());
    }

    [Fact]
    public async Task A_word_file_ends_failed_with_conversion_failed_when_gotenberg_does_not_answer_in_time()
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
                ["Processing:MaxAttempts"] = "1",
            },
        };
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx(GraphsPages));

        var document = await ProcessedAsync(admin, upload);
        Assert.Equal(("failed", "conversionFailed"), (document.Status, document.Failure));
    }
}
