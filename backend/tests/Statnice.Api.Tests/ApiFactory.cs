using System.Net;
using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Api.Tests;

/// <summary>
/// Runs the real API in memory with the given database connection string and admin credentials.
/// Only the AI provider is faked: <see cref="Embeddings"/> and <see cref="Chat"/> replace OpenRouter at the
/// embedding and chat ports. <see cref="Logs"/> holds every message the app logs.
/// <see cref="Clock"/> is the app's clock.
/// Word conversion goes to <see cref="UnreachableGotenberg"/> unless a test sets <c>Gotenberg:BaseUrl</c>
/// to a <see cref="GotenbergFixture"/>.
/// </summary>
public sealed class ApiFactory(
    string? connectionString,
    string? adminUserName = ApiFactory.AdminUserName,
    string? adminPassword = ApiFactory.AdminPassword) : WebApplicationFactory<Program>
{
    public const string AdminUserName = "admin";
    public const string AdminPassword = "correct horse battery staple";

    /// <summary>The address requests arrive from in tests: the nginx container on the internal network.</summary>
    public static readonly IPAddress NginxAddress = IPAddress.Parse("172.18.0.5");

    public const string EmbeddingModel = "test/embedding-model";

    public const string ChatModel = "test/chat-model";

    /// <summary>Signs CAPTCHA challenges; with <c>Captcha:MaxNumber</c> 1000 tests solve them at once (<see cref="CaptchaApi"/>).</summary>
    public const string CaptchaHmacKey = "test-captcha-key-of-at-least-32-characters";

    /// <summary>A Gotenberg address nothing listens on (port 9 is the discard service).</summary>
    public const string UnreachableGotenberg = "http://127.0.0.1:9";

    private readonly string _storagePath = Path.Combine(Path.GetTempPath(), $"statnice-test-{Guid.NewGuid():N}");

    /// <summary>The files in the app's file storage, as paths relative to the storage folder.</summary>
    public IReadOnlyList<string> StoredFiles() =>
        Directory.Exists(_storagePath)
            ? Directory.EnumerateFiles(_storagePath, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(_storagePath, f)).ToList()
            : [];

    /// <summary>Configuration on top of the valid defaults; a <c>null</c> value removes a setting.</summary>
    public Dictionary<string, string?> Settings { get; } = [];

    public FakeEmbeddingGenerator Embeddings { get; init; } = new(EmbeddingModel);

    public FakeChatClient Chat { get; } = new(ChatModel);

    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>
    /// When set, the app talks to <c>OpenRouter:BaseUrl</c> through the real AI adapters instead of
    /// <see cref="Embeddings"/> and <see cref="Chat"/> (see <see cref="FakeOpenRouterServer"/>).
    /// </summary>
    public bool UseRealAiClients { get; init; }

    /// <summary>
    /// Whether CAPTCHA challenges hide a number of at most 1000, so <see cref="CaptchaApi"/> solves them at once
    /// (default); otherwise the app's own default difficulty applies.
    /// </summary>
    public bool EasyCaptcha { get; init; } = true;

    /// <summary>The app's clock (<see cref="TimeProvider"/>), which a test can move forward.</summary>
    public FakeClock Clock { get; } = new();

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
        builder.UseSetting("OpenRouter:ApiKey", "test-api-key");
        builder.UseSetting("OpenRouter:EmbeddingModel", EmbeddingModel);
        builder.UseSetting("OpenRouter:ChatModel", ChatModel);
        builder.UseSetting("Storage:Path", _storagePath);
        builder.UseSetting("Gotenberg:BaseUrl", UnreachableGotenberg);
        builder.UseSetting("Captcha:HmacKey", CaptchaHmacKey);
        if (EasyCaptcha)
        {
            builder.UseSetting("Captcha:MaxNumber", "1000");
        }
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.AddTransient<IStartupFilter, ArriveThroughNginx>();
            RecordStartupFailures(services);
            if (!UseRealAiClients)
            {
                services.RemoveAll<IEmbeddingGenerator<string, Embedding<float>>>();
                services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(Embeddings);
                services.RemoveAll<IChatClient>();
                services.AddSingleton<IChatClient>(Chat);
            }

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
        builder.ConfigureLogging(logging => logging
            .AddProvider(Logs)
            .AddFilter<CapturingLoggerProvider>(null, LogLevel.Trace));
    }

    /// <summary>How long to wait between building the app's host and starting it (to force start-up races).</summary>
    public TimeSpan DelayBeforeStart { get; init; }

    private Exception? _startupFailure;

    /// <summary>
    /// Starts the app like the base class, but reports why it failed to start. The app runs its own
    /// <c>Main</c> on another thread: when start-up validation fails there, the app disposes its services,
    /// and if that happens before this thread starts the host, the base class only sees an
    /// <see cref="ObjectDisposedException"/>. The validation error is recorded and rethrown instead.
    /// </summary>
    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = builder.Build();
        Thread.Sleep(DelayBeforeStart);
        try
        {
            host.Start();
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref _startupFailure) is { } startupFailure)
        {
            ExceptionDispatchInfo.Throw(startupFailure);
        }

        return host;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(_storagePath))
        {
            Directory.Delete(_storagePath, recursive: true);
        }
    }

    /// <summary>Wraps the app's start-up validator so that its error is recorded in <see cref="_startupFailure"/>.</summary>
    private void RecordStartupFailures(IServiceCollection services)
    {
        var validator = services.Last(d => d.ServiceType == typeof(IStartupValidator));
        services.Remove(validator);
        services.AddTransient<IStartupValidator>(provider => new RecordingStartupValidator(
            (IStartupValidator)(validator.ImplementationInstance
                ?? validator.ImplementationFactory?.Invoke(provider)
                ?? ActivatorUtilities.CreateInstance(provider, validator.ImplementationType!)),
            failure => Volatile.Write(ref _startupFailure, failure)));
    }

    private sealed class RecordingStartupValidator(IStartupValidator inner, Action<Exception> record) : IStartupValidator
    {
        public void Validate()
        {
            try
            {
                inner.Validate();
            }
            catch (Exception exception)
            {
                record(exception);
                throw;
            }
        }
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
