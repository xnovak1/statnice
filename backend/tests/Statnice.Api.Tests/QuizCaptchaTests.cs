using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static Statnice.Api.Tests.DocumentApi;

namespace Statnice.Api.Tests;

/// <summary>
/// The CAPTCHA on the quiz (L2, L1): a visitor's request for a question and for an evaluation carries a solved
/// challenge, like a question to the chat. A missing or invalid solution is refused with 403 <c>captchaFailed</c>
/// after validation and before the daily cap and the rate limit, so it uses up nothing; the admin needs none.
/// </summary>
public sealed class QuizCaptchaTests(PostgresFixture postgres)
{
    private static readonly Uri QuestionsUri = new("/api/quiz/questions", UriKind.Relative);
    private static readonly Uri EvaluationsUri = new("/api/quiz/evaluations", UriKind.Relative);

    private static readonly IPAddress Visitor = IPAddress.Parse("203.0.113.21");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_gets_a_question_and_an_evaluation_only_with_solved_challenges()
    {
        await using var factory = new ApiFactory(postgres);
        await UploadMatrixAsync(factory);
        using var visitor = factory.CreateBrowserClient(Visitor);

        await AssertCaptchaFailedAsync(await GenerateAsync(visitor, captcha: null));
        await AssertCaptchaFailedAsync(await GenerateAsync(visitor, captcha: "not base64!"));
        var question = await QuestionAsync(await GenerateAsync(visitor, await CaptchaApi.SolveAsync(visitor)));

        factory.Chat.Answer = ["""{"verdict":"correct","feedback":"Ano [1]."}"""];
        await AssertCaptchaFailedAsync(await EvaluateAsync(visitor, question, "Pole čísel.", captcha: null));
        var evaluated = await EvaluateAsync(visitor, question, "Pole čísel.", await CaptchaApi.SolveAsync(visitor));
        Assert.Equal(HttpStatusCode.OK, evaluated.StatusCode);

        Assert.Equal(2, factory.Chat.Prompts.Count);
    }

    [Fact]
    public async Task A_solution_is_used_only_once_across_the_chat_and_the_quiz()
    {
        await using var factory = new ApiFactory(postgres);
        await UploadMatrixAsync(factory);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var captcha = await CaptchaApi.SolveAsync(visitor);
        var question = await QuestionAsync(await GenerateAsync(visitor, captcha));

        await AssertCaptchaFailedAsync(await GenerateAsync(visitor, captcha));
        await AssertCaptchaFailedAsync(await EvaluateAsync(visitor, question, "Pole čísel.", captcha));
    }

    [Fact]
    public async Task The_logged_in_admin_needs_no_solution()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await UploadMatrixAsync(factory);
        var question = await QuestionAsync(await GenerateAsync(admin, captcha: null));
        factory.Chat.Answer = ["""{"verdict":"correct","feedback":"Ano [1]."}"""];

        Assert.Equal(HttpStatusCode.OK, (await EvaluateAsync(admin, question, "Pole čísel.", captcha: null)).StatusCode);
    }

    [Fact]
    public async Task An_invalid_evaluation_is_rejected_as_such_before_its_solution_is_checked_or_used()
    {
        await using var factory = new ApiFactory(postgres);
        await UploadMatrixAsync(factory);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var question = await QuestionAsync(await GenerateAsync(visitor, await CaptchaApi.SolveAsync(visitor)));
        var captcha = await CaptchaApi.SolveAsync(visitor);

        await AssertRejectedAsync(await EvaluateAsync(visitor, question, " ", captcha), HttpStatusCode.BadRequest, "emptyAnswer");
        await AssertRejectedAsync(await EvaluateAsync(visitor, question, " ", captcha: null), HttpStatusCode.BadRequest, "emptyAnswer");

        factory.Chat.Answer = ["""{"verdict":"correct","feedback":"Ano [1]."}"""];
        Assert.Equal(HttpStatusCode.OK, (await EvaluateAsync(visitor, question, "Pole čísel.", captcha)).StatusCode);
    }

    [Fact]
    public async Task A_refused_solution_uses_up_neither_the_rate_limit_nor_any_AI_call()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["QuestionRateLimit:PermitLimit"] = "2" } };
        await UploadMatrixAsync(factory);
        using var visitor = factory.CreateBrowserClient(Visitor);
        var question = await QuestionAsync(await GenerateAsync(visitor, await CaptchaApi.SolveAsync(visitor)));
        var prompts = factory.Chat.Prompts.Count;

        for (var i = 0; i < 3; i++)
        {
            await AssertCaptchaFailedAsync(await GenerateAsync(visitor, captcha: null));
            await AssertCaptchaFailedAsync(await EvaluateAsync(visitor, question, "Pole čísel.", captcha: null));
        }

        Assert.Equal(prompts, factory.Chat.Prompts.Count);
        factory.Chat.Answer = ["""{"verdict":"correct","feedback":"Ano [1]."}"""];
        Assert.Equal(HttpStatusCode.OK, (await EvaluateAsync(visitor, question, "Pole čísel.", await CaptchaApi.SolveAsync(visitor))).StatusCode);
    }

    [Fact]
    public async Task The_solution_is_checked_before_the_daily_cap()
    {
        await using var factory = new ApiFactory(postgres) { Settings = { ["CostCap:DailyLimit"] = "0.01" } };
        using var admin = await UploadMatrixAsync(factory);
        factory.Chat.Cost = 0.01m;
        var question = await QuestionAsync(await GenerateAsync(admin, captcha: null));
        using var visitor = factory.CreateBrowserClient(Visitor);

        await AssertCaptchaFailedAsync(await GenerateAsync(visitor, captcha: null));
        await AssertCaptchaFailedAsync(await EvaluateAsync(visitor, question, "Pole čísel.", captcha: null));

        await AssertRejectedAsync(
            await GenerateAsync(visitor, await CaptchaApi.SolveAsync(visitor)), HttpStatusCode.TooManyRequests, "dailyCapReached");
        await AssertRejectedAsync(
            await EvaluateAsync(visitor, question, "Pole čísel.", await CaptchaApi.SolveAsync(visitor)),
            HttpStatusCode.TooManyRequests,
            "dailyCapReached");
    }

    /// <summary>Logs the admin in and uploads a one-chunk document to ask about; returns the admin's client.</summary>
    private static async Task<HttpClient> UploadMatrixAsync(ApiFactory factory)
    {
        var admin = await LogInAsync(factory);
        var upload = await UploadAsync(admin, "Matice.pdf", TestPdfs.WithText([(12, "A matrix is a rectangular array of numbers.")]));
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        return admin;
    }

    private static async Task<HttpResponseMessage> GenerateAsync(HttpClient client, string? captcha) =>
        await client.PostAsJsonAsync(QuestionsUri, new { captcha }, Ct);

    private static async Task<HttpResponseMessage> EvaluateAsync(HttpClient client, QuestionBody question, string answer, string? captcha) =>
        await client.PostAsJsonAsync(EvaluationsUri, new { question = question.Question, chunkIds = question.ChunkIds, answer, captcha }, Ct);

    private static async Task<QuestionBody> QuestionAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QuestionBody>(Ct))!;
    }

    private static async Task AssertCaptchaFailedAsync(HttpResponseMessage response) =>
        await AssertRejectedAsync(response, HttpStatusCode.Forbidden, "captchaFailed");

    private static async Task AssertRejectedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(code, problem.GetProperty("code").GetString());
    }

    private sealed record QuestionBody(string Question, List<Guid> ChunkIds);
}
