using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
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

    /// <summary>The address requests arrive from in tests: the nginx container on the internal network.</summary>
    public static readonly IPAddress NginxAddress = IPAddress.Parse("172.18.0.5");

    /// <summary>Runs against a fresh database of its own, so tests running in parallel share no state.</summary>
    public ApiFactory(PostgresFixture postgres)
        : this(postgres.CreateIsolatedConnectionString())
    {
    }

    /// <summary>
    /// A client over HTTPS: the auth cookie is <c>Secure</c>, so the client only sends it back over HTTPS.
    /// It keeps cookies between requests like a browser.
    /// </summary>
    /// <param name="clientAddress">The browser's public address, which nginx passes on in <c>X-Forwarded-For</c>.</param>
    public HttpClient CreateBrowserClient(IPAddress? clientAddress = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        if (clientAddress is not null)
        {
            client.DefaultRequestHeaders.Add("X-Forwarded-For", clientAddress.ToString());
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{DatabaseOptions.ConnectionStringName}", connectionString);
        builder.UseSetting("Admin:UserName", adminUserName);
        builder.UseSetting("Admin:Password", adminPassword);
        builder.ConfigureServices(services => services.AddTransient<IStartupFilter, ArriveThroughNginx>());
    }

    /// <summary>
    /// The in-memory test server has no peer address; give every request the nginx container's,
    /// like production, so the client IP comes from <c>X-Forwarded-For</c>.
    /// </summary>
    private sealed class ArriveThroughNginx : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = NginxAddress;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
