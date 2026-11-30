using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Statnice.Api.Tests;

/// <summary>
/// The real AI adapters (not the fakes) read the <c>usage.cost</c> OpenRouter reports for each call, so it
/// counts towards the daily cost cap (F9).
/// </summary>
public sealed class OpenRouterCostTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_cost_OpenRouter_reports_for_embedding_and_answering_a_question_counts_towards_the_cap()
    {
        await using var openRouter = await FakeOpenRouterServer.StartAsync();
        openRouter.EmbeddingCost = 0.004m;
        openRouter.ChatCost = 0.006m;
        await using var factory = new ApiFactory(postgres)
        {
            UseRealAiClients = true,
            Settings = { ["OpenRouter:BaseUrl"] = openRouter.BaseUrl.ToString(), ["CostCap:DailyLimit"] = "0.01" },
        };
        using var visitor = factory.CreateBrowserClient();

        var first = await AskAsync(visitor, "What is a matrix?");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("done", (await ServerSentEvents.ReadAllAsync(first, Ct))[^1].Type);

        var second = await AskAsync(visitor, "What is a determinant?");
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Contains(factory.Logs.Messages, m => m.Contains("(QuestionEmbedding) costing 0.004", StringComparison.Ordinal));
        Assert.Contains(factory.Logs.Messages, m => m.Contains("(Chat) costing 0.006", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_cost_OpenRouter_reports_for_embedding_a_document_counts_towards_the_cap()
    {
        await using var openRouter = await FakeOpenRouterServer.StartAsync();
        openRouter.EmbeddingCost = 0.01m;
        await using var factory = new ApiFactory(postgres)
        {
            UseRealAiClients = true,
            Settings = { ["OpenRouter:BaseUrl"] = openRouter.BaseUrl.ToString(), ["CostCap:DailyLimit"] = "0.01" },
        };
        using var admin = await DocumentApi.LogInAsync(factory);
        var upload = await DocumentApi.UploadAsync(admin, "Matice.pdf", TestPdfs.WithText([(12, "A matrix.")]));
        Assert.Equal("ready", (await upload.Content.ReadFromJsonAsync<DocumentApi.DocumentBody>(Ct))!.Status);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAsync(admin, "What is a matrix?")).StatusCode);
        Assert.Contains(factory.Logs.Messages, m => m.Contains("(DocumentEmbedding) costing 0.01", StringComparison.Ordinal));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> AskAsync(HttpClient client, string question)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/chat", UriKind.Relative))
        {
            Content = JsonContent.Create(new { question, captcha = await CaptchaApi.SolveAsync(client) }),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
    }
}
