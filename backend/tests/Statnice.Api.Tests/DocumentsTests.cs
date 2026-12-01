using System.Net;
using System.Net.Http.Json;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

public sealed class DocumentsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task An_uploaded_pdf_with_text_ends_ready_with_the_settings_it_was_processed_with_and_is_listed_for_visitors()
    {
        await using var factory = new ApiFactory(postgres)
        {
            Settings = { ["Chunking:Length"] = "300", ["Chunking:Overlap"] = "30" },
        };
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Lineární algebra.pdf", TestPdfs.WithText([(12, "Vectors and matrices.")]));
        var document = await ProcessedAsync(admin, upload);
        Assert.NotNull(document);
        Assert.Equal("Lineární algebra.pdf", document.Name);
        Assert.Equal(("pdf", "pdf"), (document.OriginalFormat, document.Format));
        Assert.Equal("ready", document.Status);
        Assert.Null(document.Failure);
        Assert.Equal(new ProcessingSettingsBody(ApiFactory.EmbeddingModel, 300, 30), document.ProcessedWith);

        using var visitor = factory.CreateBrowserClient();
        var listed = await visitor.GetFromJsonAsync<List<DocumentBody>>(DocumentsUri, Ct);
        Assert.Equal([new DocumentBody(document.Id, "Lineární algebra.pdf", "pdf", "pdf", "ready")], listed);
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

        var document = await UploadProcessedAsync(admin, "algebra.pdf", pdf);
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
        var document = await ProcessedAsync(admin, upload);
        Assert.Equal(("failed", "noExtractableText", (ProcessingSettingsBody?)null), (document!.Status, document.Failure, document.ProcessedWith));
        var listed = Assert.Single((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.Equal((document.Id, "failed", "noExtractableText"), (listed.Id, listed.Status, listed.Failure));
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Fact]
    public async Task A_pdf_the_ai_provider_cannot_embed_ends_failed()
    {
        // Retrying is covered by AsyncProcessingTests.
        await using var factory = new ApiFactory(postgres) { Settings = { ["Processing:MaxAttempts"] = "1" } };
        factory.Embeddings.Failure = new HttpRequestException("OpenRouter is unavailable.");
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "notes.pdf", TestPdfs.WithText([(12, "Some text.")]));

        var document = await ProcessedAsync(admin, upload);
        Assert.Equal(("failed", "embeddingFailed"), (document!.Status, document.Failure));
    }

    [Fact]
    public async Task Visitors_download_the_original_file_under_its_name()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var pdf = TestPdfs.WithText([(12, "Eigenvalues and eigenvectors.")]);
        var document = await UploadProcessedAsync(admin, "Vlastní čísla.pdf", pdf);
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

    [Fact]
    public async Task A_document_whose_file_is_not_stored_yet_cannot_be_downloaded_and_its_staged_original_is_never_served()
    {
        var converter = new GatedPdfConverter(TestPdfs.WithText([(12, "A graph has vertices and edges.")]));
        await using var app = new ApiFactory(postgres);
        await using var factory = converter.In(app);
        using var admin = await GatedPdfConverter.LogInAsync(factory);
        using var visitor = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var upload = await UploadAsync(admin, "Grafy.docx", TestWordDocuments.Docx([(12, "A graph has vertices and edges.")]));
        var id = (await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct))!.Id;
        // The job is converting: only the staged original is stored.
        await converter.Called.Task.WaitAsync(ProcessingTimeout, Ct);

        await AssertRejectedAsync(await visitor.GetAsync(FileUri(id), Ct), HttpStatusCode.Conflict, "documentNotReady");
        var details = await visitor.GetFromJsonAsync<DocumentDetailsBody>(DocumentUri(id), Ct);
        Assert.Equal(("processing", false), (details!.Status, details.FileAvailable));

        converter.Gate.SetResult();
        Assert.Equal("ready", (await WaitUntilProcessedAsync(admin, id)).Status);
        var download = await visitor.GetAsync(FileUri(id), Ct);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.True((await visitor.GetFromJsonAsync<DocumentDetailsBody>(DocumentUri(id), Ct))!.FileAvailable);
    }

    [Fact]
    public async Task A_failed_document_cannot_be_downloaded()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var document = await UploadProcessedAsync(admin, "scan.pdf", TestPdfs.WithoutText());
        Assert.Equal("failed", document.Status);

        using var visitor = factory.CreateBrowserClient();
        await AssertRejectedAsync(await visitor.GetAsync(FileUri(document.Id), Ct), HttpStatusCode.Conflict, "documentNotReady");
        var details = await visitor.GetFromJsonAsync<DocumentDetailsBody>(DocumentUri(document.Id), Ct);
        Assert.Equal(("failed", false), (details!.Status, details.FileAvailable));
    }

    [Fact]
    public async Task Visitors_get_a_documents_details_for_the_viewer()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var uploaded = await UploadProcessedAsync(admin, "Grafy.pdf", TestPdfs.WithText([(12, "Graphs and trees.")]));
        using var visitor = factory.CreateBrowserClient();

        var document = await visitor.GetFromJsonAsync<DocumentBody>(DocumentUri(uploaded!.Id), Ct);

        Assert.Equal(new DocumentBody(uploaded.Id, "Grafy.pdf", "pdf", "pdf", "ready"), document);
    }

    [Fact]
    public async Task The_details_of_a_document_that_does_not_exist_are_404()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient();

        var response = await visitor.GetAsync(DocumentUri(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_viewer_streams_a_document_file_in_ranges()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var pdf = TestPdfs.WithText([(12, "Eigenvalues and eigenvectors.")]);
        var document = await UploadProcessedAsync(admin, "algebra.pdf", pdf);
        using var visitor = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, FileUri(document!.Id));
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(10, 19);

        var part = await visitor.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(pdf[10..20], await part.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(pdf.Length, part.Content.Headers.ContentRange?.Length);
    }

    [Theory]
    [InlineData("notes.txt", "plain text, not a PDF")]
    [InlineData("notes.odt", "PK\u0003\u0004 an OpenDocument file")]
    [InlineData("notes", "%PDF-1.7 no extension")]
    public async Task A_file_of_an_unsupported_type_is_rejected(string fileName, string content)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, fileName, System.Text.Encoding.UTF8.GetBytes(content));

        await AssertRejectedAsync(upload, HttpStatusCode.BadRequest, "unsupportedFileType");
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
}
