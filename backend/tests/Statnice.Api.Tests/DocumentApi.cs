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

    public sealed record DocumentBody(Guid Id, string Name, string OriginalFormat, string Format, string Status);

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
