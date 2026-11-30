using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Statnice.Api.Tests;

/// <summary>
/// OpenRouter's OpenAI-compatible API over real HTTP, for testing the real AI adapters: <c>/embeddings</c>
/// and streaming <c>/chat/completions</c> answer like OpenRouter, reporting <see cref="EmbeddingCost"/> and
/// <see cref="ChatCost"/> as <c>usage.cost</c>, the chat in its last chunk.
/// </summary>
public sealed class FakeOpenRouterServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private FakeOpenRouterServer(WebApplication app) => _app = app;

    public decimal EmbeddingCost { get; set; }

    public decimal ChatCost { get; set; }

    /// <summary>The API's base URL, to set as <c>OpenRouter:BaseUrl</c>.</summary>
    public Uri BaseUrl => new(_app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First() + "/api/v1");

    public static async Task<FakeOpenRouterServer> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var server = new FakeOpenRouterServer(app);
        app.MapPost("/api/v1/embeddings", server.EmbeddingsAsync);
        app.MapPost("/api/v1/chat/completions", server.ChatAsync);
        await app.StartAsync();
        return server;
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private async Task EmbeddingsAsync(HttpContext context)
    {
        using var request = await JsonDocument.ParseAsync(context.Request.Body);
        var input = request.RootElement.GetProperty("input");
        var count = input.ValueKind == JsonValueKind.Array ? input.GetArrayLength() : 1;
        var vector = new float[FakeEmbeddingGenerator.Dimensions];
        vector[0] = 1;
        await context.Response.WriteAsJsonAsync(new
        {
            @object = "list",
            model = request.RootElement.GetProperty("model").GetString(),
            data = Enumerable.Range(0, count).Select(i => new { @object = "embedding", index = i, embedding = vector }),
            usage = new { prompt_tokens = count, total_tokens = count, cost = EmbeddingCost },
        });
    }

    private async Task ChatAsync(HttpContext context)
    {
        context.Response.ContentType = "text/event-stream";
        string Chunk(string content, string? finishReason, string usage = "") =>
            "data: {\"id\":\"gen-1\",\"object\":\"chat.completion.chunk\",\"created\":1,\"model\":\"m\"," +
            $"\"choices\":[{{\"index\":0,\"delta\":{{\"content\":{JsonSerializer.Serialize(content)}}},\"finish_reason\":{(finishReason is null ? "null" : $"\"{finishReason}\"")}}}]{usage}}}\n\n";
        await context.Response.WriteAsync(Chunk("An answer.", null));
        await context.Response.WriteAsync(Chunk(string.Empty, "stop",
            $",\"usage\":{{\"prompt_tokens\":10,\"completion_tokens\":2,\"total_tokens\":12,\"cost\":{ChatCost.ToString(CultureInfo.InvariantCulture)},\"is_byok\":false}}"));
        await context.Response.WriteAsync("data: [DONE]\n\n");
    }
}
