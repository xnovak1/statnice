using System.Net;
using System.Net.Http.Json;
using System.Text;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>
/// HTML uploads (F2, F3): sanitized, split by heading, chunked and embedded; each chunk points to the
/// elements it came from by their anchors, so a citation can scroll the viewer to them (F4).
/// </summary>
public sealed class HtmlDocumentsTests(PostgresFixture postgres)
{
    private const string Graphs = """
        <!DOCTYPE html>
        <html lang="cs">
        <head><meta charset="utf-8"><title>Grafy</title></head>
        <body>
          <h1>Grafy</h1>
          <p>Graf je množina vrcholů spojených hranami.</p>
          <h2>Stromy</h2>
          <p>Strom je souvislý graf bez cyklů.</p>
          <ul><li>Les je graf bez cyklů.</li></ul>
        </body>
        </html>
        """;

    [Fact]
    public async Task An_uploaded_html_file_ends_ready_with_chunks_by_heading_that_point_to_their_elements()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.html", Encoding.UTF8.GetBytes(Graphs));

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal(("Grafy.html", "ready", "html", "html"), (document!.Name, document.Status, document.OriginalFormat, document.Format));
        var chunks = (await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(document.Id), Ct))!;
        Assert.Equal(
            [
                "Grafy\n\nGraf je množina vrcholů spojených hranami.",
                "Stromy\n\nStrom je souvislý graf bez cyklů.\n\nLes je graf bez cyklů.",
            ],
            chunks.Select(c => c.Text));
        Assert.Equal(["Grafy", "Stromy"], chunks.Select(c => c.Heading));
        Assert.All(chunks, c => Assert.Null(c.Page));
        Assert.All(chunks, c => Assert.Empty(c.Regions));

        // Each anchor names an element of the stored file that holds that part of the chunk's text.
        var html = await factory.CreateBrowserClient().GetStringAsync(FileUri(document.Id), Ct);
        var parsed = await new AngleSharp.Html.Parser.HtmlParser().ParseDocumentAsync(html, Ct);
        Assert.Equal(
            [["Grafy", "Graf je množina vrcholů spojených hranami."], ["Stromy", "Strom je souvislý graf bez cyklů.", "Les je graf bez cyklů."]],
            chunks.Select(c => c.Anchors!.Select(a => parsed.QuerySelector($"[data-anchor=\"{a}\"]")?.TextContent.Trim()).ToList()));
    }

    [Fact]
    public async Task Scripts_event_handlers_and_other_active_content_are_removed_from_the_stored_file()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        const string dangerous = """
            <html><head><script>alert('head')</script></head>
            <body onload="alert('load')">
              <h1 onclick="alert('click')">Grafy</h1>
              <p>Graf je množina vrcholů. <a href="javascript:alert('link')">Odkaz</a></p>
              <script>alert('body')</script>
              <iframe src="https://example.com"></iframe>
              <object data="evil.swf"></object>
              <img src="x" onerror="alert('img')">
              <p data-anchor="a1" style="background: url(javascript:alert('css'))">Strom je graf.</p>
            </body></html>
            """;

        var upload = await UploadAsync(admin, "Grafy.htm", Encoding.UTF8.GetBytes(dangerous));

        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal("ready", document!.Status);
        var html = await factory.CreateBrowserClient().GetStringAsync(FileUri(document.Id), Ct);
        Assert.DoesNotContain("alert", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<object", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Graf je množina vrcholů.", html, StringComparison.Ordinal);
        // An anchor in the upload is not kept, so it cannot pass for one the app set.
        var parsed = await new AngleSharp.Html.Parser.HtmlParser().ParseDocumentAsync(html, Ct);
        Assert.Equal(["a1", "a2", "a3"], parsed.QuerySelectorAll("[data-anchor]").Select(e => e.GetAttribute("data-anchor")));
        Assert.Equal("Strom je graf.", parsed.QuerySelector("[data-anchor=\"a3\"]")?.TextContent);
    }

    [Fact]
    public async Task Visitors_download_the_sanitized_file_under_its_name_and_it_cannot_run_scripts_when_opened()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var document = await (await UploadAsync(admin, "Grafy.html", Encoding.UTF8.GetBytes(Graphs)))
            .Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);

        using var visitor = factory.CreateBrowserClient();
        var listed = await visitor.GetFromJsonAsync<List<DocumentBody>>(DocumentsUri, Ct);
        Assert.Equal([new DocumentBody(document!.Id, "Grafy.html", "html", "html", "ready")], listed);
        var download = await visitor.GetAsync(FileUri(document.Id), Ct);

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("text/html", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", download.Content.Headers.ContentType?.CharSet);
        Assert.Equal("Grafy.html", download.Content.Headers.ContentDisposition?.FileNameStar);
        // Should the file be opened from the API directly, the browser runs it sandboxed, without scripts.
        Assert.Equal("sandbox", Assert.Single(download.Headers.GetValues("Content-Security-Policy")));
        var stored = await download.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(stored.Length, document.SizeBytes);
    }

    [Fact]
    public async Task A_file_in_another_encoding_is_stored_as_utf8()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        const string text = """<html><head><meta charset="windows-1250"></head><body><p>Příliš žluťoučký kůň</p></body></html>""";

        var upload = await UploadAsync(admin, "Kun.html", CodePagesEncoding(1250).GetBytes(text));

        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        var chunk = Assert.Single((await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(document!.Id), Ct))!);
        Assert.Equal("Příliš žluťoučký kůň", chunk.Text);
        var html = await factory.CreateBrowserClient().GetStringAsync(FileUri(document.Id), Ct);
        Assert.Contains("Příliš žluťoučký kůň", html, StringComparison.Ordinal);
        Assert.Contains("<meta charset=\"utf-8\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_binary_file_named_as_html_is_rejected_and_nothing_is_stored()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Grafy.html", TestPdfs.WithText([(12, "Not HTML.")])[..64].Concat(new byte[] { 0, 1, 2 }).ToArray());

        await AssertRejectedAsync(upload, HttpStatusCode.BadRequest, "invalidHtml");
        Assert.Empty((await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!);
        Assert.Empty(factory.Embeddings.Inputs);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body><script>alert('only a script')</script><img src=\"a.png\"></body></html>")]
    public async Task An_html_file_without_text_ends_failed(string html)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var upload = await UploadAsync(admin, "Prazdny.html", Encoding.UTF8.GetBytes(html));

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal(("failed", "noExtractableText"), (document!.Status, document.Failure));
    }

    [Fact]
    public async Task A_citation_of_an_html_document_names_its_section_and_the_anchors_of_the_cited_elements()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Retrieval:TopK"] = "1" } };
        using var admin = await LogInAsync(factory);
        var document = await (await UploadAsync(admin, "Grafy.html", Encoding.UTF8.GetBytes(Graphs)))
            .Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        var cited = (await admin.GetFromJsonAsync<List<ChunkBody>>(ChunksUri(document!.Id), Ct))![1];
        factory.Chat.Answer = ["Strom nemá cykly [1]."];
        using var visitor = factory.CreateBrowserClient();

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/chat", UriKind.Relative))
        {
            Content = JsonContent.Create(new { question = "Strom je souvislý graf bez cyklů.", captcha = await CaptchaApi.SolveAsync(visitor) }),
        };
        var events = await ServerSentEvents.ReadAllAsync(await visitor.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct), Ct);

        var citation = Assert.Single(events.Single(e => e.Type == "citations").Data.GetProperty("citations").EnumerateArray());
        Assert.Equal(document.Id, citation.GetProperty("documentId").GetGuid());
        Assert.Equal("html", citation.GetProperty("documentFormat").GetString());
        Assert.Equal("Stromy", citation.GetProperty("heading").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, citation.GetProperty("page").ValueKind);
        Assert.Empty(citation.GetProperty("regions").EnumerateArray());
        Assert.Equal(cited.Anchors, citation.GetProperty("anchors").EnumerateArray().Select(a => a.GetString()!));
    }

    private static Encoding CodePagesEncoding(int codePage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(codePage);
    }
}
