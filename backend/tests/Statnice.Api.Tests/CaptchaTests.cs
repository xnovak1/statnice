using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Statnice.Api.Tests;

/// <summary>
/// The CAPTCHA on questions (L2): a visitor's question carries the solution of a proof-of-work challenge the
/// server issued (ALTCHA). A missing or invalid solution is refused with 403 <c>captchaFailed</c> before it uses
/// up anything; the logged-in admin needs none. Tests solve the low-difficulty challenges by brute force.
/// </summary>
public sealed class CaptchaTests(PostgresFixture postgres)
{
    private static readonly Uri ChatUri = new("/api/chat", UriKind.Relative);

    private static readonly IPAddress Visitor = IPAddress.Parse("203.0.113.9");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitors_question_with_a_solved_challenge_is_answered()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);

        await AssertAnsweredAsync(await AskAsync(visitor, await CaptchaApi.SolveAsync(visitor)));
    }

    [Fact]
    public async Task A_visitors_question_without_a_solution_is_refused()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);

        await AssertCaptchaFailedAsync(await AskAsync(visitor, captcha: null));
    }

    [Fact]
    public async Task A_challenge_is_signed_has_the_configured_difficulty_and_expires_after_its_lifetime()
    {
        await using var factory = new ApiFactory(postgres)
        {
            Settings = { ["Captcha:MaxNumber"] = "500", ["Captcha:ChallengeLifetimeMinutes"] = "7" },
        };
        using var visitor = factory.CreateBrowserClient(Visitor);
        var issuedAt = factory.Clock.GetUtcNow();

        var response = await visitor.GetAsync(CaptchaApi.ChallengeUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var challenge = (await response.Content.ReadFromJsonAsync<CaptchaApi.ChallengeBody>(Ct))!;
        Assert.Equal("SHA-256", challenge.Algorithm);
        Assert.Equal(500, challenge.Maxnumber);
        Assert.Matches("^[0-9a-f]{64}$", challenge.Challenge);
        Assert.Matches("^[0-9a-f]{64}$", challenge.Signature);
        var expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(
            Regex.Match(challenge.Salt, @"\?expires=(\d+)&$").Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.InRange(expires, issuedAt.AddMinutes(7).AddSeconds(-1), issuedAt.AddMinutes(7).AddSeconds(30));
        Assert.InRange(CaptchaApi.Solve(challenge).Number, 0, 500);
    }

    [Fact]
    public async Task By_default_a_challenge_hides_a_number_up_to_100_000_for_10_minutes()
    {
        await using var factory = new ApiFactory(postgres) { EasyCaptcha = false };
        using var visitor = factory.CreateBrowserClient(Visitor);
        var issuedAt = factory.Clock.GetUtcNow();

        var challenge = await CaptchaApi.FetchAsync(visitor);

        Assert.Equal(100_000, challenge.Maxnumber);
        var expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(
            Regex.Match(challenge.Salt, @"\?expires=(\d+)&$").Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.InRange(expires, issuedAt.AddMinutes(10).AddSeconds(-1), issuedAt.AddMinutes(10).AddSeconds(30));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("bm90IGpzb24=")]
    [InlineData("eyJhbGdvcml0aG0iOiJTSEEtMjU2In0=")]
    public async Task A_malformed_solution_is_refused(string captcha)
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);

        await AssertCaptchaFailedAsync(await AskAsync(visitor, captcha));
    }

    [Fact]
    public async Task A_solution_whose_challenge_was_not_signed_by_the_server_is_refused()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var issued = await CaptchaApi.FetchAsync(visitor);

        // A bot makes up an easy challenge for the salt, keeping the server's signature.
        var forged = new CaptchaApi.SolutionBody(issued.Algorithm, Sha256Hex(issued.Salt + "0"), 0, issued.Salt, issued.Signature);

        await AssertCaptchaFailedAsync(await AskAsync(visitor, CaptchaApi.Encode(forged)));
    }

    [Fact]
    public async Task A_solution_with_its_salt_changed_to_expire_later_is_refused()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var solution = CaptchaApi.Solve(await CaptchaApi.FetchAsync(visitor));

        var later = solution with { Salt = solution.Salt.Replace("expires=", "expires=9", StringComparison.Ordinal) };

        await AssertCaptchaFailedAsync(await AskAsync(visitor, CaptchaApi.Encode(later)));
    }

    [Fact]
    public async Task A_solution_with_the_wrong_number_is_refused()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var solution = CaptchaApi.Solve(await CaptchaApi.FetchAsync(visitor));

        var wrong = solution with { Number = solution.Number + 1 };

        await AssertCaptchaFailedAsync(await AskAsync(visitor, CaptchaApi.Encode(wrong)));
    }

    [Fact]
    public async Task An_expired_solution_is_refused()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Captcha:ChallengeLifetimeMinutes"] = "10" } };
        using var visitor = factory.CreateBrowserClient(Visitor);
        var captcha = await CaptchaApi.SolveAsync(visitor);

        factory.Clock.Advance(TimeSpan.FromMinutes(10).Add(TimeSpan.FromSeconds(1)));

        await AssertCaptchaFailedAsync(await AskAsync(visitor, captcha));
    }

    [Fact]
    public async Task A_solution_shortly_before_it_expires_is_accepted()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["Captcha:ChallengeLifetimeMinutes"] = "10" } };
        using var visitor = factory.CreateBrowserClient(Visitor);
        var captcha = await CaptchaApi.SolveAsync(visitor);

        factory.Clock.Advance(TimeSpan.FromMinutes(9));

        await AssertAnsweredAsync(await AskAsync(visitor, captcha));
    }

    [Fact]
    public async Task A_solution_is_used_only_once()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var captcha = await CaptchaApi.SolveAsync(visitor);
        await AssertAnsweredAsync(await AskAsync(visitor, captcha));

        await AssertCaptchaFailedAsync(await AskAsync(visitor, captcha));
    }

    [Fact]
    public async Task The_logged_in_admin_needs_no_solution()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await DocumentApi.LogInAsync(factory);

        await AssertAnsweredAsync(await AskAsync(admin, captcha: null));
    }

    [Fact]
    public async Task A_refused_solution_uses_up_neither_the_rate_limit_nor_any_AI_call()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["QuestionRateLimit:PermitLimit"] = "1" } };
        using var visitor = factory.CreateBrowserClient(Visitor);

        for (var i = 0; i < 3; i++)
        {
            await AssertCaptchaFailedAsync(await AskAsync(visitor, captcha: null));
        }

        Assert.Empty(factory.Embeddings.Inputs);
        Assert.Empty(factory.Chat.Prompts);
        await AssertAnsweredAsync(await AskAsync(visitor, await CaptchaApi.SolveAsync(visitor)));
    }

    [Fact]
    public async Task An_invalid_question_is_rejected_as_such_before_its_solution_is_checked_or_used()
    {
        await using var factory = new ApiFactory(postgres);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var captcha = await CaptchaApi.SolveAsync(visitor);

        var invalid = await AskAsync(visitor, captcha, question: " ");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("emptyQuestion", problem.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(visitor, captcha: null, question: " ")).StatusCode);

        await AssertAnsweredAsync(await AskAsync(visitor, captcha));
    }

    [Fact]
    public async Task The_solution_is_checked_before_the_daily_cap()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        factory.Chat.Cost = 0.01m;
        using (var admin = await DocumentApi.LogInAsync(factory))
        {
            await AssertAnsweredAsync(await AskAsync(admin, captcha: null));
        }

        using var visitor = factory.CreateBrowserClient(Visitor);
        await AssertCaptchaFailedAsync(await AskAsync(visitor, captcha: null));

        var capped = await AskAsync(visitor, await CaptchaApi.SolveAsync(visitor));
        Assert.Equal(HttpStatusCode.TooManyRequests, capped.StatusCode);
        var problem = await capped.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("dailyCapReached", problem.GetProperty("code").GetString());
    }

    private static string Sha256Hex(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static async Task AssertAnsweredAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = await ServerSentEvents.ReadAllAsync(response, Ct);
        Assert.Equal("done", events[^1].Type);
        response.Dispose();
    }

    private static async Task AssertCaptchaFailedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("captchaFailed", problem.GetProperty("code").GetString());
    }

    private static async Task<HttpResponseMessage> AskAsync(
        HttpClient client, string? captcha, string question = "What is a matrix?")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ChatUri)
        {
            Content = JsonContent.Create(new { question, captcha }),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
    }
}
