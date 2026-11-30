using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>
/// The daily cap on AI cost (F9): every AI call records what OpenRouter charged for it, and once the day's
/// total (from midnight Europe/Prague) reaches <c>CostCap:DailyLimit</c>, questions are refused with
/// <c>dailyCapReached</c> before any AI call. The fake clients report scripted costs.
/// </summary>
public sealed class CostCapTests(PostgresFixture postgres)
{
    private static readonly Uri ChatUri = new("/api/chat", UriKind.Relative);

    /// <summary>Noon in Prague (CET, UTC+1) on an ordinary day.</summary>
    private static readonly DateTimeOffset Noon = new(2026, 11, 20, 11, 0, 0, TimeSpan.Zero);

    [Theory]
    // A question costs 0.004 to embed and 0.006 to answer: 0.010 in all.
    [InlineData("0.010", false)]
    [InlineData("0.0101", true)]
    public async Task Once_the_days_chat_and_question_embedding_costs_reach_the_cap_questions_are_refused_before_any_AI_call(
        string limit, bool secondAnswered)
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = limit } };
        factory.Embeddings.CostPerCall = 0.004m;
        factory.Chat.Cost = 0.006m;
        using var visitor = factory.CreateBrowserClient();

        await AssertAnsweredAsync(await AskAsync(visitor, "What is a matrix?"));
        var embedded = factory.Embeddings.Inputs.Count;
        var second = await AskAsync(visitor, "What is a determinant?");

        if (secondAnswered)
        {
            await AssertAnsweredAsync(second);
        }
        else
        {
            await AssertCapReachedAsync(second);
            Assert.Single(factory.Chat.Prompts);
            Assert.Equal(embedded, factory.Embeddings.Inputs.Count);
        }
    }

    [Fact]
    public async Task Embedding_a_document_at_upload_counts_towards_the_cap()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        using var admin = await LogInAsync(factory);
        factory.Embeddings.CostPerCall = 0.01m;
        Assert.Equal("ready", (await UploadProcessedAsync(admin, "Matice.pdf", TestPdfs.WithText([(12, "A matrix.")]))).Status);
        using var visitor = factory.CreateBrowserClient();

        await AssertCapReachedAsync(await AskAsync(visitor, "What is a matrix?"));
        Assert.Empty(factory.Chat.Prompts);
    }

    [Fact]
    public async Task Embedding_documents_again_when_re_indexing_counts_towards_the_cap()
    {
        var connectionString = postgres.CreateIsolatedConnectionString();
        var storage = Path.Combine(Path.GetTempPath(), $"statnice-cap-{Guid.NewGuid():N}");
        try
        {
            Guid id;
            await using (var before = new ApiFactory(connectionString) { Settings = { ["Storage:Path"] = storage } })
            {
                using var admin = await LogInAsync(before);
                var document = await UploadProcessedAsync(admin, "Matice.pdf", TestPdfs.WithText([(12, "A matrix.")]));
                Assert.Equal("ready", document.Status);
                id = document.Id;
            }

            // Another chunk length outdates the document; only re-indexing costs anything now.
            await using var after = new ApiFactory(connectionString)
            {
                Settings = { ["Storage:Path"] = storage, ["Chunking:Length"] = "256", ["CostCap:DailyLimit"] = "0.01" },
            };
            using var client = await LogInAsync(after);
            after.Embeddings.CostPerCall = 0.01m;
            var reindex = await client.PostAsync(new Uri("/api/admin/documents/reindex", UriKind.Relative), null, Ct);
            Assert.Equal(HttpStatusCode.Accepted, reindex.StatusCode);
            Assert.Equal("ready", (await WaitUntilProcessedAsync(client, id)).Status);

            await AssertCapReachedAsync(await AskAsync(client, "What is a matrix?"));
        }
        finally
        {
            if (Directory.Exists(storage))
            {
                Directory.Delete(storage, recursive: true);
            }
        }
    }

    [Fact]
    public async Task The_admin_is_not_exempt_from_the_cap()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        factory.Chat.Cost = 0.01m;
        using var admin = await LogInAsync(factory);

        await AssertAnsweredAsync(await AskAsync(admin, "What is a matrix?"));

        await AssertCapReachedAsync(await AskAsync(admin, "What is a determinant?"));
    }

    [Fact]
    public async Task The_cap_resets_at_midnight_in_Prague()
    {
        // 23:30 in Prague (CET) on 20 November is 22:30 UTC; midnight there is 23:00 UTC.
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        var clock = factory.Clock;
        clock.Set(new DateTimeOffset(2026, 11, 20, 22, 30, 0, TimeSpan.Zero));
        factory.Chat.Cost = 0.01m;
        using var visitor = factory.CreateBrowserClient();
        await AssertAnsweredAsync(await AskAsync(visitor, "What is a matrix?"));

        // The clock runs on from where it is set, so a little before the second.
        clock.Set(new DateTimeOffset(2026, 11, 20, 22, 59, 58, TimeSpan.Zero));
        await AssertCapReachedAsync(await AskAsync(visitor, "What is a determinant?"));

        clock.Set(new DateTimeOffset(2026, 11, 20, 23, 0, 0, TimeSpan.Zero));
        await AssertAnsweredAsync(await AskAsync(visitor, "What is a determinant?"));
    }

    [Fact]
    public async Task Costs_and_counts_are_logged_but_never_the_question()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        factory.Clock.Set(Noon);
        factory.Embeddings.CostPerCall = 0.004m;
        factory.Chat.Cost = 0.006m;
        using var visitor = factory.CreateBrowserClient();

        await AssertAnsweredAsync(await AskAsync(visitor, "secret-question-one"));
        await AssertCapReachedAsync(await AskAsync(visitor, "secret-question-two"));

        var messages = factory.Logs.Messages.ToList();
        Assert.Contains(messages, m => m.Contains("QuestionEmbedding", StringComparison.Ordinal) && m.Contains("0.004", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("Chat", StringComparison.Ordinal) && m.Contains("0.006", StringComparison.Ordinal));
        var refusal = Assert.Single(messages, m => m.StartsWith("Warning ", StringComparison.Ordinal) && m.Contains("cap", StringComparison.Ordinal));
        Assert.Contains("2 AI calls", refusal, StringComparison.Ordinal);
        Assert.Contains("0.010", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain(messages, m => m.Contains("secret-question", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_call_the_provider_reports_no_cost_for_is_logged_as_a_warning()
    {
        await using var factory = new ApiFactory(postgres);
        factory.Chat.Cost = null;
        using var visitor = factory.CreateBrowserClient();

        await AssertAnsweredAsync(await AskAsync(visitor, "What is a matrix?"));

        Assert.Contains(factory.Logs.Messages, m =>
            m.StartsWith("Warning ", StringComparison.Ordinal) && m.Contains("no cost", StringComparison.Ordinal) && m.Contains("Chat", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_answer_the_provider_fails_in_the_middle_of_still_counts_as_an_AI_call()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        factory.Embeddings.CostPerCall = 0.01m;
        factory.Chat.Answer = ["An ", "answer."];
        factory.Chat.Failure = new HttpRequestException("OpenRouter is down");
        factory.Chat.FailAfter = 1;
        using var visitor = factory.CreateBrowserClient();

        var first = await AskAsync(visitor, "What is a matrix?");
        Assert.Equal("error", (await ServerSentEvents.ReadAllAsync(first, Ct))[^1].Type);

        // The final chunk with OpenRouter's cost never came, so the answer is recorded as costing nothing.
        await AssertCapReachedAsync(await AskAsync(visitor, "What is a determinant?"));
        AssertCallsCounted(factory, 2);
    }

    [Fact]
    public async Task An_answer_the_visitor_leaves_in_the_middle_of_still_counts_as_an_AI_call()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        factory.Embeddings.CostPerCall = 0.01m;
        factory.Chat.Answer = ["An ", "answer."];
        factory.Chat.StallAfter = 1;
        using var visitor = factory.CreateBrowserClient();

        using (var first = await AskAsync(visitor, "What is a matrix?"))
        {
            await using var stream = await first.Content.ReadAsStreamAsync(Ct);
            await using var events = System.Net.ServerSentEvents.SseParser.Create(stream).EnumerateAsync(Ct).GetAsyncEnumerator(Ct);
            Assert.True(await events.MoveNextAsync());
            Assert.Equal("delta", events.Current.EventType);
        }

        await WaitUntilAsync(() => factory.Logs.Messages.Any(m => m.Contains("(Chat)", StringComparison.Ordinal)));
        await AssertCapReachedAsync(await AskAsync(visitor, "What is a determinant?"));
        AssertCallsCounted(factory, 2);
    }

    private static void AssertCallsCounted(ApiFactory factory, int calls)
    {
        var refusal = Assert.Single(factory.Logs.Messages, m => m.StartsWith("Warning ", StringComparison.Ordinal) && m.Contains("cap", StringComparison.Ordinal));
        Assert.Contains($"{calls} AI calls", refusal, StringComparison.Ordinal);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> AskAsync(HttpClient client, string question)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ChatUri) { Content = JsonContent.Create(new { question, captcha = await CaptchaApi.SolveAsync(client) }) };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
    }

    private static async Task AssertAnsweredAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("done", (await ServerSentEvents.ReadAllAsync(response, Ct))[^1].Type);
    }

    private static async Task AssertCapReachedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("dailyCapReached", problem.GetProperty("code").GetString());
    }
}
