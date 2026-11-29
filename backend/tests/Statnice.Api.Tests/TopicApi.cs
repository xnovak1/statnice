using System.Net.Http.Json;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>Calls to the exam topic endpoints (F6), and their response bodies, shared by the topic tests.</summary>
public static class TopicApi
{
    public static readonly Uri TopicsUri = new("/api/topics", UriKind.Relative);
    public static readonly Uri AdminTopicsUri = new("/api/admin/topics", UriKind.Relative);

    public static Uri AdminTopicUri(Guid topicId) => new($"/api/admin/topics/{topicId}", UriKind.Relative);

    public static Uri DocumentTopicsUri(Guid documentId) => new($"/api/admin/documents/{documentId}/topics", UriKind.Relative);

    public static Uri DocumentsWithTopicUri(Guid topicId) => new($"/api/documents?topicId={topicId}", UriKind.Relative);

    public static Task<HttpResponseMessage> CreateTopicAsync(HttpClient client, string name) =>
        client.PostAsJsonAsync(AdminTopicsUri, new { name }, Ct);

    public static async Task<TopicBody> CreatedTopicAsync(HttpClient admin, string name)
    {
        var response = await CreateTopicAsync(admin, name);
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TopicBody>(Ct))!;
    }

    public static Task<HttpResponseMessage> RenameTopicAsync(HttpClient client, Guid topicId, string name) =>
        client.PutAsJsonAsync(AdminTopicUri(topicId), new { name }, Ct);

    public static Task<HttpResponseMessage> SetDocumentTopicsAsync(HttpClient client, Guid documentId, params Guid[] topicIds) =>
        client.PutAsJsonAsync(DocumentTopicsUri(documentId), new { topicIds }, Ct);

    public static async Task<List<TopicBody>> ListTopicsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<TopicBody>>(TopicsUri, Ct))!;

    public sealed record TopicBody(Guid Id, string Name);
}
