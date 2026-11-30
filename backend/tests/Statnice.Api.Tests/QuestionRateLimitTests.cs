using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Statnice.Api.Tests;

/// <summary>
/// The per-IP limit on questions (F9): each client address may ask a configured number of questions per
/// fixed window (by default 20 per hour); the logged-in admin is not limited. The clock is faked.
/// </summary>
public sealed class QuestionRateLimitTests(PostgresFixture postgres)
{
    private static readonly Uri ChatUri = new("/api/chat", UriKind.Relative);

    private static readonly IPAddress Visitor = IPAddress.Parse("203.0.113.7");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_21st_question_in_an_hour_is_rejected_with_a_code_and_the_time_to_ask_again()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var windowStart = factory.Clock.GetUtcNow();

        for (var i = 0; i < 20; i++)
        {
            await AssertAnsweredAsync(await AskAsync(visitor));
        }

        factory.Clock.Advance(TimeSpan.FromMinutes(59));
        var rejected = await AskAsync(visitor);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("rateLimited", problem.GetProperty("code").GetString());
        // The window opened with the first question and lasts an hour; about a minute of it is left.
        var retryAt = problem.GetProperty("retryAt").GetDateTimeOffset();
        Assert.InRange(retryAt, windowStart.AddHours(1), windowStart.AddHours(1).AddSeconds(30));
        var retryAfter = rejected.Headers.RetryAfter?.Delta;
        Assert.NotNull(retryAfter);
        Assert.InRange(retryAfter.Value, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task A_different_address_is_not_affected_by_another_reaching_the_limit()
    {
        await using var factory = LimitedTo(2);
        using var visitor = factory.CreateBrowserClient(Visitor);
        using var other = factory.CreateBrowserClient(IPAddress.Parse("198.51.100.20"));
        await ExhaustAsync(visitor, 2);

        await AssertAnsweredAsync(await AskAsync(other));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAsync(visitor)).StatusCode);
    }

    [Fact]
    public async Task A_new_window_allows_questions_again()
    {
        await using var factory = LimitedTo(2);
        using var visitor = factory.CreateBrowserClient(Visitor);
        await ExhaustAsync(visitor, 2);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAsync(visitor)).StatusCode);

        factory.Clock.Advance(TimeSpan.FromHours(1));

        await AssertAnsweredAsync(await AskAsync(visitor));
        await AssertAnsweredAsync(await AskAsync(visitor));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAsync(visitor)).StatusCode);
    }

    [Fact]
    public async Task The_limit_and_the_window_are_configurable()
    {
        await using var factory = LimitedTo(1, windowMinutes: 10);
        using var visitor = factory.CreateBrowserClient(Visitor);
        await ExhaustAsync(visitor, 1);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAsync(visitor)).StatusCode);

        factory.Clock.Advance(TimeSpan.FromMinutes(10));

        await AssertAnsweredAsync(await AskAsync(visitor));
    }

    [Fact]
    public async Task The_logged_in_admin_is_not_limited()
    {
        await using var factory = LimitedTo(2);
        using var admin = await DocumentApi.LogInAsync(factory);

        for (var i = 0; i < 5; i++)
        {
            await AssertAnsweredAsync(await AskAsync(admin));
        }
    }

    [Fact]
    public async Task A_visitor_cannot_escape_the_limit_by_sending_their_own_forwarded_address()
    {
        await using var factory = LimitedTo(2);
        using var visitor = factory.CreateBrowserClient();

        // nginx appends the address the connection came from; whatever the browser sent stays to its left.
        HttpResponseMessage? last = null;
        for (var i = 0; i < 3; i++)
        {
            last = await AskAsync(visitor, forwardedFor: $"10.0.0.{i + 1}, 192.0.2.{i + 1}, {Visitor}");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
    }

    [Fact]
    public async Task Questions_rejected_as_invalid_do_not_use_up_the_limit()
    {
        await using var factory = LimitedTo(1);
        using var visitor = factory.CreateBrowserClient(Visitor);

        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(visitor, question: " ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(visitor, topicId: Guid.NewGuid())).StatusCode);

        await AssertAnsweredAsync(await AskAsync(visitor));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAsync(visitor)).StatusCode);
    }

    [Fact]
    public async Task Questions_refused_for_the_daily_cap_do_not_use_up_the_limit()
    {
        await using var factory = new ApiFactory(postgres)
        {
            Settings = { ["QuestionRateLimit:PermitLimit"] = "1", ["CostCap:DailyLimit"] = "0.01" },
        };
        factory.Chat.Cost = 0.01m;
        using (var admin = await DocumentApi.LogInAsync(factory))
        {
            await AssertAnsweredAsync(await AskAsync(admin));
        }

        using var visitor = factory.CreateBrowserClient(Visitor);
        for (var i = 0; i < 2; i++)
        {
            var refused = await AskAsync(visitor);
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("dailyCapReached", problem.GetProperty("code").GetString());
        }
    }

    private ApiFactory LimitedTo(int questions, int windowMinutes = 60) =>
        new(postgres)
        {
            Settings =
            {
                ["QuestionRateLimit:PermitLimit"] = questions.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["QuestionRateLimit:WindowMinutes"] = windowMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            },
        };

    private static async Task ExhaustAsync(HttpClient client, int questions)
    {
        for (var i = 0; i < questions; i++)
        {
            await AssertAnsweredAsync(await AskAsync(client));
        }
    }

    private static async Task AssertAnsweredAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = await ServerSentEvents.ReadAllAsync(response, Ct);
        Assert.Equal("done", events[^1].Type);
        response.Dispose();
    }

    private static async Task<HttpResponseMessage> AskAsync(
        HttpClient client, string? forwardedFor = null, string question = "What is a matrix?", Guid? topicId = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ChatUri)
        {
            Content = JsonContent.Create(new { question, topicId, captcha = await CaptchaApi.SolveAsync(client) }),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
    }
}
