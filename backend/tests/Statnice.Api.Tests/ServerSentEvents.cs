using System.Net.ServerSentEvents;
using System.Text.Json;

namespace Statnice.Api.Tests;

/// <summary>An event of a <c>text/event-stream</c> response, with its JSON data.</summary>
public sealed record ServerSentEvent(string Type, JsonElement Data);

public static class ServerSentEvents
{
    public static async Task<List<ServerSentEvent>> ReadAllAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var events = new List<ServerSentEvent>();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(cancellationToken))
        {
            events.Add(new ServerSentEvent(item.EventType, JsonDocument.Parse(item.Data).RootElement.Clone()));
        }

        return events;
    }
}
