using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Statnice.Api.Tests;

/// <summary>A real Gotenberg container (LibreOffice behind an HTTP API) for the Word upload tests.</summary>
public sealed class GotenbergFixture : IAsyncLifetime
{
    /// <summary>Keep in sync with the image in <c>Statnice.AppHost</c>.</summary>
    public const string Image = "gotenberg/gotenberg:9.10.3";

    private const int Port = 3000;

    private readonly IContainer _container = new ContainerBuilder(Image)
        .WithPortBinding(Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(Port).ForPath("/health")))
        .Build();

    public string BaseUrl => $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}";

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
