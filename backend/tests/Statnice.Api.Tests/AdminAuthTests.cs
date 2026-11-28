using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Statnice.Api.Tests;

public sealed class AdminAuthTests(PostgresFixture postgres)
{
    private static readonly Uri LogInUri = new("/api/auth/login", UriKind.Relative);
    private static readonly Uri LogOutUri = new("/api/auth/logout", UriKind.Relative);
    private static readonly Uri MeUri = new("/api/auth/me", UriKind.Relative);
    private static readonly IPAddress Attacker = IPAddress.Parse("203.0.113.7");
    private static readonly Uri AdminOverviewUri = new("/api/admin/overview", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_endpoints_return_401_to_visitors()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();

        var response = await client.GetAsync(AdminOverviewUri, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_admin_logs_in_with_the_configured_credentials_and_reaches_admin_endpoints()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();

        var logIn = await LogInAsync(client, ApiFactory.AdminUserName, ApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.NoContent, logIn.StatusCode);
        var overview = await client.GetFromJsonAsync<OverviewBody>(AdminOverviewUri, Ct);
        Assert.Equal(ApiFactory.AdminUserName, overview?.UserName);
        var me = await client.GetFromJsonAsync<MeBody>(MeUri, Ct);
        Assert.Equal(new MeBody(true, ApiFactory.AdminUserName), me);
    }

    [Fact]
    public async Task The_authentication_cookie_is_http_only_secure_and_same_site_strict()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();

        var logIn = await LogInAsync(client, ApiFactory.AdminUserName, ApiFactory.AdminPassword);

        var cookie = Assert.Single(logIn.Headers.GetValues("Set-Cookie"));
        var attributes = cookie.Split(';', StringSplitOptions.TrimEntries).Skip(1).Select(a => a.ToUpperInvariant()).ToList();
        Assert.StartsWith("__Host-statnice-auth=", cookie, StringComparison.Ordinal);
        Assert.Contains("HTTPONLY", attributes);
        Assert.Contains("SECURE", attributes);
        Assert.Contains("SAMESITE=STRICT", attributes);
    }

    [Fact]
    public async Task Visitors_are_reported_as_not_logged_in()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();

        var me = await client.GetFromJsonAsync<MeBody>(MeUri, Ct);

        Assert.Equal(new MeBody(false, null), me);
    }

    [Fact]
    public async Task A_wrong_user_name_and_a_wrong_password_return_the_same_error()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();

        var wrongUserName = await LogInAsync(client, "someone-else", ApiFactory.AdminPassword);
        var wrongPassword = await LogInAsync(client, ApiFactory.AdminUserName, "not the password at all");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongUserName.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(await BodyWithoutTraceIdAsync(wrongUserName), await BodyWithoutTraceIdAsync(wrongPassword));
        Assert.Contains("Invalid user name or password.", await wrongPassword.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Repeated_failed_log_ins_block_that_client_even_for_the_right_password()
    {
        await using var factory = new ApiFactory(postgres);
        using var attacker = factory.CreateBrowserClient(clientAddress: Attacker);

        await FailAsync(attacker, times: 5);

        var rightPassword = await LogInAsync(attacker, ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, rightPassword.StatusCode);
        Assert.Equal(await BodyWithoutTraceIdAsync(await LogInAsync(attacker, "someone-else", "wrong password")),
            await BodyWithoutTraceIdAsync(rightPassword));
    }

    [Fact]
    public async Task An_attacker_cannot_lock_the_admin_out_from_another_address()
    {
        await using var factory = new ApiFactory(postgres);
        using var attacker = factory.CreateBrowserClient(clientAddress: Attacker);
        using var admin = factory.CreateBrowserClient(clientAddress: IPAddress.Parse("198.51.100.20"));

        await FailAsync(attacker, times: 20);

        var logIn = await LogInAsync(admin, ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.NoContent, logIn.StatusCode);
    }

    [Fact]
    public async Task A_spoofed_forwarded_address_does_not_escape_the_block()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();

        // The attacker forges the start of the header; the proxy in front of nginx appends their real address.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await LogInFromAsync(client, $"10.0.0.{attempt}, 198.51.100.{attempt}, {Attacker}", "not the password at all");
        }

        var rightPassword = await LogInFromAsync(client, $"192.0.2.99, {Attacker}", ApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, rightPassword.StatusCode);
    }

    [Fact]
    public async Task Logging_out_ends_the_admin_session()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();
        await LogInAsync(client, ApiFactory.AdminUserName, ApiFactory.AdminPassword);

        var logOut = await client.PostAsync(LogOutUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(AdminOverviewUri, Ct)).StatusCode);
        Assert.Equal(new MeBody(false, null), await client.GetFromJsonAsync<MeBody>(MeUri, Ct));
    }

    [Theory]
    [InlineData("/api/auth/register")]
    [InlineData("/api/auth/signup")]
    [InlineData("/api/register")]
    public async Task There_is_no_registration_endpoint(string path)
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateBrowserClient();

        var response = await client.PostAsJsonAsync(
            new Uri(path, UriKind.Relative), new { userName = "intruder", password = "intruder-password" }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Restarting_does_not_duplicate_the_admin_account()
    {
        var connectionString = postgres.CreateIsolatedConnectionString();
        await using (var first = new ApiFactory(connectionString))
        {
            first.CreateClient().Dispose();
        }

        await using var second = new ApiFactory(connectionString);
        using var client = second.CreateBrowserClient();

        await using var scope = second.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        Assert.Equal([ApiFactory.AdminUserName], await users.Users.Select(u => u.UserName).ToListAsync(Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await LogInAsync(client, ApiFactory.AdminUserName, ApiFactory.AdminPassword)).StatusCode);
    }

    private static Task<HttpResponseMessage> LogInAsync(HttpClient client, string userName, string password) =>
        client.PostAsJsonAsync(LogInUri, new { userName, password }, Ct);

    private static async Task FailAsync(HttpClient client, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            await LogInAsync(client, ApiFactory.AdminUserName, "not the password at all");
        }
    }

    private static async Task<HttpResponseMessage> LogInFromAsync(HttpClient client, string forwardedFor, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, LogInUri)
        {
            Content = JsonContent.Create(new { userName = ApiFactory.AdminUserName, password }),
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await client.SendAsync(request, Ct);
    }

    private static async Task<string> BodyWithoutTraceIdAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, object>>(Ct);
        body!.Remove("traceId");
        return string.Join(";", body.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));
    }

    private sealed record OverviewBody(string UserName);

    private sealed record MeBody(bool IsAuthenticated, string? UserName);
}
