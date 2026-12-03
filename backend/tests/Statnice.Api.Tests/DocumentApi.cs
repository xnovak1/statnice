using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Statnice.Api.Tests;

/// <summary>Calls to the document endpoints, and their response bodies, shared by the document tests.</summary>
public static class DocumentApi
{
    public static readonly Uri AdminDocumentsUri = new("/api/admin/documents", UriKind.Relative);
    public static readonly Uri DocumentsUri = new("/api/documents", UriKind.Relative);

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Uri ChunksUri(Guid documentId) => new($"/api/admin/documents/{documentId}/chunks", UriKind.Relative);

    public static Uri AdminDocumentUri(Guid documentId) => new($"/api/admin/documents/{documentId}", UriKind.Relative);

    public static Uri DocumentUri(Guid documentId) => new($"/api/documents/{documentId}", UriKind.Relative);

    public static Uri FileUri(Guid documentId) => new($"/api/documents/{documentId}/file", UriKind.Relative);

    public static async Task<ProblemBody> AssertRejectedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemBody>(Ct);
        Assert.Equal(code, problem?.Code);
        return problem!;
    }

    /// <summary>
    /// Waits until the app has logged <paramref name="count"/> messages containing <paramref name="text"/>, and returns
    /// the last of them.
    /// </summary>
    public static async Task<string> LoggedAsync(ApiFactory factory, string text, int count = 1)
    {
        var deadline = DateTime.UtcNow + ProcessingTimeout;
        while (true)
        {
            var messages = factory.Logs.Messages.Where(m => m.Contains(text, StringComparison.Ordinal)).ToList();
            if (messages.Count >= count)
            {
                return messages[count - 1];
            }

            Assert.True(DateTime.UtcNow < deadline, $"{count} messages containing \"{text}\" were not logged within {ProcessingTimeout}.");
            await Task.Delay(TimeSpan.FromMilliseconds(20), Ct);
        }
    }

    public static async Task<HttpClient> LogInAsync(ApiFactory factory)
    {
        var client = factory.CreateBrowserClient();
        var logIn = await client.PostAsJsonAsync(
            new Uri("/api/auth/login", UriKind.Relative),
            new { userName = ApiFactory.AdminUserName, password = ApiFactory.AdminPassword },
            Ct);
        Assert.Equal(HttpStatusCode.NoContent, logIn.StatusCode);
        return client;
    }

    /// <summary>Uploads a file, assigning it the given topics.</summary>
    public static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, string fileName, byte[] content, params IEnumerable<string> topicIds)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);
        foreach (var topicId in topicIds)
        {
            form.Add(new StringContent(topicId), "topicIds");
        }

        return await client.PostAsync(AdminDocumentsUri, form, Ct);
    }

    /// <summary>How long a test waits for the background worker to process a document.</summary>
    public static readonly TimeSpan ProcessingTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Polls the admin list until the document has finished processing (ready or failed), and returns it as listed.
    /// Fails when it is still processing after <see cref="ProcessingTimeout"/>.
    /// </summary>
    public static async Task<AdminDocumentBody> WaitUntilProcessedAsync(HttpClient admin, Guid documentId)
    {
        var deadline = DateTime.UtcNow + ProcessingTimeout;
        while (true)
        {
            var listed = (await admin.GetFromJsonAsync<List<AdminDocumentBody>>(AdminDocumentsUri, Ct))!
                .SingleOrDefault(d => d.Id == documentId);
            if (listed is not null && listed.Status != "processing")
            {
                return listed;
            }

            Assert.True(DateTime.UtcNow < deadline, $"Document {documentId} was still processing after {ProcessingTimeout}.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }
    }

    /// <summary>
    /// The upload was accepted (202, the document <c>processing</c>); waits until it is processed and returns it.
    /// </summary>
    public static async Task<AdminDocumentBody> ProcessedAsync(HttpClient admin, HttpResponseMessage upload)
    {
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var accepted = await upload.Content.ReadFromJsonAsync<AdminDocumentBody>(Ct);
        Assert.Equal("processing", accepted!.Status);
        return await WaitUntilProcessedAsync(admin, accepted.Id);
    }

    /// <summary>Uploads a file and waits until it is processed; returns the document as listed then.</summary>
    public static async Task<AdminDocumentBody> UploadProcessedAsync(
        HttpClient admin, string fileName, byte[] content, params IEnumerable<string> topicIds) =>
        await ProcessedAsync(admin, await UploadAsync(admin, fileName, content, topicIds));

    public sealed record DocumentBody(Guid Id, string Name, string OriginalFormat, string Format, string Status);

    /// <summary>A document's details for the viewer: whether its file can be opened (<c>/file</c> is 409 otherwise).</summary>
    public sealed record DocumentDetailsBody(Guid Id, string Name, string Status, bool FileAvailable);

    public sealed record AdminDocumentBody(
        Guid Id,
        string Name,
        string OriginalFormat,
        string Format,
        string Status,
        long SizeBytes,
        string? Failure,
        ProcessingSettingsBody? ProcessedWith,
        bool Outdated = false);

    public sealed record ProblemBody(string? Code, long? MaxFileSizeBytes, int? MaxNameLength = null);

    public sealed record ChunkBody(
        int Index,
        string Text,
        int? Page,
        string? Heading,
        List<RegionBody> Regions,
        int EmbeddingDimensions,
        List<string>? Anchors = null);

    public sealed record RegionBody(int Page, double X, double Y, double Width, double Height);

    public sealed record ProcessingSettingsBody(string EmbeddingModel, int ChunkLength, int ChunkOverlap);
}
