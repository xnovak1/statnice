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
        Assert.Equal("ready", (await DocumentApi.ProcessedAsync(admin, upload)).Status);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAsync(admin, "What is a matrix?")).StatusCode);
        Assert.Contains(factory.Logs.Messages, m => m.Contains("(DocumentEmbedding) costing 0.01", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_quiz_asks_OpenRouter_for_structured_output_and_its_costs_count_towards_the_cap()
    {
        await using var openRouter = await FakeOpenRouterServer.StartAsync();
        await using var factory = new ApiFactory(postgres)
        {
            UseRealAiClients = true,
            Settings = { ["OpenRouter:BaseUrl"] = openRouter.BaseUrl.ToString() },
        };
        using var admin = await DocumentApi.LogInAsync(factory);
        Assert.Equal("ready", (await DocumentApi.UploadProcessedAsync(admin, "Matice.pdf", TestPdfs.WithText([(12, "A matrix is an array.")]))).Status);
        using var visitor = factory.CreateBrowserClient();
        openRouter.ChatCost = 0.004m;
        openRouter.Reply = "Co je matice?";

        var questionResponse = await visitor.PostAsJsonAsync(
            new Uri("/api/quiz/questions", UriKind.Relative), new { captcha = await CaptchaApi.SolveAsync(visitor) }, Ct);
        Assert.Equal(HttpStatusCode.OK, questionResponse.StatusCode);
        var question = await questionResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        Assert.Equal("Co je matice?", question.GetProperty("question").GetString());

        openRouter.ChatCost = 0.006m;
        openRouter.Reply = """{"verdict":"correct","feedback":"Ano [1]."}""";
        var evaluation = await visitor.PostAsJsonAsync(
            new Uri("/api/quiz/evaluations", UriKind.Relative),
            new { question = "Co je matice?", chunkIds = question.GetProperty("chunkIds"), answer = "Pole.", captcha = await CaptchaApi.SolveAsync(visitor) },
            Ct);

        Assert.Equal(HttpStatusCode.OK, evaluation.StatusCode);
        Assert.Equal("correct", (await evaluation.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("verdict").GetString());
        var format = openRouter.ChatRequests.Last().GetProperty("response_format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.Contains("verdict", format.GetProperty("json_schema").GetProperty("schema").GetRawText(), StringComparison.Ordinal);
        Assert.Contains(factory.Logs.Messages, m => m.Contains("(QuizQuestion) costing 0.004", StringComparison.Ordinal));
        Assert.Contains(factory.Logs.Messages, m => m.Contains("(QuizEvaluation) costing 0.006", StringComparison.Ordinal));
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
