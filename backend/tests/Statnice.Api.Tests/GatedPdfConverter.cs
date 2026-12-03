using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Statnice.Application.Documents;

namespace Statnice.Api.Tests;

/// <summary>
/// Stands in for Gotenberg: converts every Word file to the given PDF, but only once <see cref="Gate"/> is released,
/// so a test can act while a processing job is converting, before it has stored the document's file.
/// </summary>
public sealed class GatedPdfConverter(byte[] pdf) : IPdfConverter
{
    public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completed when the first conversion starts.</summary>
    public TaskCompletionSource Called { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<byte[]> ConvertAsync(ReadOnlyMemory<byte> content, string fileName, CancellationToken cancellationToken)
    {
        Called.TrySetResult();
        await Gate.Task.WaitAsync(cancellationToken);
        return pdf;
    }

    /// <summary>The app of <paramref name="app"/> with this converter; its files and logs stay on <paramref name="app"/>.</summary>
    public WebApplicationFactory<Program> In(ApiFactory app) =>
        app.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IPdfConverter>();
            services.AddSingleton<IPdfConverter>(this);
        }));

    /// <summary>A browser client of <paramref name="factory"/> logged in as the admin.</summary>
    public static async Task<HttpClient> LogInAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var logIn = await client.PostAsJsonAsync(
            new Uri("/api/auth/login", UriKind.Relative),
            new { userName = ApiFactory.AdminUserName, password = ApiFactory.AdminPassword },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, logIn.StatusCode);
        return client;
    }
}
