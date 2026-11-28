using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Api.Tests;

/// <summary>Runs the real API in memory with the given database connection string and admin credentials.</summary>
public sealed class ApiFactory(
    string? connectionString,
    string? adminUserName = ApiFactory.AdminUserName,
    string? adminPassword = ApiFactory.AdminPassword) : WebApplicationFactory<Program>
{
    public const string AdminUserName = "admin";
    public const string AdminPassword = "correct horse battery staple";

    /// <summary>Runs against a fresh database of its own, so tests running in parallel share no state.</summary>
    public ApiFactory(PostgresFixture postgres)
        : this(postgres.CreateIsolatedConnectionString())
    {
    }

    /// <summary>
    /// A client over HTTPS: the auth cookie is <c>Secure</c>, so the client only sends it back over HTTPS.
    /// It keeps cookies between requests like a browser.
    /// </summary>
    public HttpClient CreateBrowserClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{DatabaseOptions.ConnectionStringName}", connectionString);
        builder.UseSetting("Admin:UserName", adminUserName);
        builder.UseSetting("Admin:Password", adminPassword);
    }
}
