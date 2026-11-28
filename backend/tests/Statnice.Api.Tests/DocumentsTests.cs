using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Statnice.Api.Tests;

public sealed class DocumentsTests(PostgresFixture postgres)
{
    private static readonly Uri AdminDocumentsUri = new("/api/admin/documents", UriKind.Relative);
    private static readonly Uri DocumentsUri = new("/api/documents", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_uploaded_pdf_with_text_ends_ready_with_the_settings_it_was_processed_with_and_is_listed_for_visitors()
    {
        await using var factory = new ApiFactory(postgres)
        {
            Settings = { ["Chunking:Length"] = "300", ["Chunking:Overlap"] = "30" },
        };
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Lineární algebra.pdf", TestPdfs.WithText([(12, "Vectors and matrices.")]));

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.NotNull(document);
        Assert.Equal("Lineární algebra.pdf", document.Name);
        Assert.Equal("pdf", document.Format);
        Assert.Equal("ready", document.Status);
        Assert.Null(document.Failure);
        Assert.Equal(new ProcessingSettingsBody(ApiFactory.EmbeddingModel, 300, 30), document.ProcessedWith);

        using var visitor = factory.CreateBrowserClient();
        var listed = await visitor.GetFromJsonAsync<List<DocumentBody>>(DocumentsUri, Ct);
        Assert.Equal([new DocumentBody(document.Id, "Lineární algebra.pdf", "pdf", "ready")], listed);
    }

    [Fact]
    public async Task Visitors_cannot_upload_or_see_the_admin_documents()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient();

        var upload = await UploadAsync(visitor, "notes.pdf", TestPdfs.WithText([(12, "Some text.")]));

        Assert.Equal(HttpStatusCode.Unauthorized, upload.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(AdminDocumentsUri, Ct)).StatusCode);
        Assert.Empty((await visitor.GetFromJsonAsync<List<DocumentBody>>(DocumentsUri, Ct))!);
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Fact]
    public async Task The_chunks_of_a_ready_pdf_keep_their_page_heading_line_boxes_and_embedding()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var pdf = TestPdfs.WithText(
            [(20, "Matrices"), (12, "A matrix is a rectangular array of numbers.")],
            [(20, "Determinants"), (12, "Determinants are defined for square matrices.")]);

        var document = await (await UploadAsync(admin, "algebra.pdf", pdf)).Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        var chunks = await admin.GetFromJsonAsync<List<ChunkBody>>(new Uri($"/api/admin/documents/{document!.Id}/chunks", UriKind.Relative), Ct);

        Assert.NotNull(chunks);
        Assert.Equal(
            ["Matrices\n\nA matrix is a rectangular array of numbers.", "Determinants\n\nDeterminants are defined for square matrices."],
            chunks.Select(c => c.Text));
        Assert.Equal([0, 1], chunks.Select(c => c.Index));
        Assert.Equal([1, 2], chunks.Select(c => c.Page));
        Assert.Equal(["Matrices", "Determinants"], chunks.Select(c => c.Heading));
        Assert.All(chunks, c => Assert.Equal(FakeEmbeddingGenerator.Dimensions, c.EmbeddingDimensions));
        Assert.Equal(chunks.Select(c => c.Text), factory.Embeddings.Inputs);

        // One box per line: the heading drawn 20 pt high at x = 72 with its baseline 72 pt below the top
        // of the page, then the paragraph line under it.
        var heading = chunks[0].Regions[0];
        var paragraph = chunks[0].Regions[1];
        Assert.Equal(2, chunks[0].Regions.Count);
        Assert.Equal(1, heading.Page);
        Assert.InRange(heading.X, 71, 73);
        Assert.InRange(heading.Y, 72 - 20, 72 - 10);
        Assert.InRange(heading.Height, 10, 20);
        Assert.InRange(heading.Width, 60, 120);
        Assert.True(paragraph.Y > heading.Y + heading.Height, "The paragraph line is below the heading.");
        Assert.Equal(2, chunks[1].Regions[0].Page);
    }

    [Fact]
    public async Task A_pdf_without_extractable_text_ends_failed_and_the_admin_sees_why()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "scan.pdf", TestPdfs.WithoutText());

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal(("failed", "noExtractableText", (ProcessingSettingsBody?)null), (document!.Status, document.Failure, document.ProcessedWith));
        var listed = Assert.Single((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.Equal((document.Id, "failed", "noExtractableText"), (listed.Id, listed.Status, listed.Failure));
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Fact]
    public async Task A_pdf_the_ai_provider_cannot_embed_ends_failed()
    {
        await using var factory = new ApiFactory(postgres);
        factory.Embeddings.Failure = new HttpRequestException("OpenRouter is unavailable.");
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "notes.pdf", TestPdfs.WithText([(12, "Some text.")]));

        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal(("failed", "embeddingFailed"), (document!.Status, document.Failure));
    }

    [Fact]
    public async Task Visitors_download_the_original_file_under_its_name()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var pdf = TestPdfs.WithText([(12, "Eigenvalues and eigenvectors.")]);
        var document = await (await UploadAsync(admin, "Vlastní čísla.pdf", pdf)).Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        using var visitor = factory.CreateBrowserClient();

        var download = await visitor.GetAsync(new Uri($"/api/documents/{document!.Id}/file", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("Vlastní čísla.pdf", download.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task Downloading_a_document_that_does_not_exist_returns_404()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient();

        var download = await visitor.GetAsync(new Uri($"/api/documents/{Guid.NewGuid()}/file", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.NotFound, download.StatusCode);
    }

    [Theory]
    [InlineData("notes.txt", "plain text, not a PDF")]
    [InlineData("notes.docx", "PK\u0003\u0004 a Word file")]
    [InlineData("notes", "%PDF-1.7 no extension")]
    public async Task A_file_of_an_unsupported_type_is_rejected(string fileName, string content)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, fileName, System.Text.Encoding.UTF8.GetBytes(content));

        await AssertRejectedAsync(upload, HttpStatusCode.BadRequest, "unsupportedFileType");
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
    }

    [Theory]
    [InlineData("This is a text file renamed to .pdf")]
    [InlineData("%PDF-1.7\nthe header of a PDF and nothing else")]
    public async Task A_pdf_file_that_is_not_a_valid_pdf_is_rejected(string content)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "broken.PDF", System.Text.Encoding.UTF8.GetBytes(content));

        await AssertRejectedAsync(upload, HttpStatusCode.BadRequest, "invalidPdf");
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
    }

    [Fact]
    public async Task A_file_over_the_configured_size_limit_is_rejected_with_the_limit()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Uploads:MaxFileSizeMegabytes"] = "1" } };
        using var admin = await LogInAsync(factory);
        var pdf = TestPdfs.WithText([(12, "Some text.")]);
        var oversized = pdf.Concat(new byte[(1024 * 1024) + 1 - pdf.Length]).ToArray();

        var upload = await UploadAsync(admin, "big.pdf", oversized);

        var problem = await AssertRejectedAsync(upload, HttpStatusCode.RequestEntityTooLarge, "fileTooLarge");
        Assert.Equal(1024 * 1024, problem.MaxFileSizeBytes);
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
    }

    [Fact]
    public async Task A_request_far_over_the_size_limit_is_cut_off_with_413()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Uploads:MaxFileSizeMegabytes"] = "1" } };
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "huge.pdf", new byte[3 * 1024 * 1024]);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, upload.StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
    }

    [Fact]
    public async Task An_upload_without_a_file_is_rejected()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        using var form = new MultipartFormDataContent { { new StringContent("x"), "something-else" } };

        var upload = await admin.PostAsync(AdminDocumentsUri, form, Ct);

        await AssertRejectedAsync(upload, HttpStatusCode.BadRequest, "missingFile");
    }

    private static async Task<ProblemBody> AssertRejectedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemBody>(Ct);
        Assert.Equal(code, problem?.Code);
        return problem!;
    }

    private static async Task<HttpClient> LogInAsync(ApiFactory factory)
    {
        var client = factory.CreateBrowserClient();
        var logIn = await client.PostAsJsonAsync(
            new Uri("/api/auth/login", UriKind.Relative),
            new { userName = ApiFactory.AdminUserName, password = ApiFactory.AdminPassword },
            Ct);
        Assert.Equal(HttpStatusCode.NoContent, logIn.StatusCode);
        return client;
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string fileName, byte[] content)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);
        return await client.PostAsync(AdminDocumentsUri, form, Ct);
    }

    private sealed record DocumentBody(Guid Id, string Name, string Format, string Status);

    private sealed record AdminDocumentBody(
        Guid Id, string Name, string Format, string Status, string? Failure, ProcessingSettingsBody? ProcessedWith);

    private sealed record ProblemBody(string? Code, long? MaxFileSizeBytes);

    private sealed record ChunkBody(
        int Index, string Text, int? Page, string? Heading, List<RegionBody> Regions, int EmbeddingDimensions);

    private sealed record RegionBody(int Page, double X, double Y, double Width, double Height);

    private sealed record ProcessingSettingsBody(string EmbeddingModel, int ChunkLength, int ChunkOverlap);
}
