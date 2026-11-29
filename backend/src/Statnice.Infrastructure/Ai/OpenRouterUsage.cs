using System.ClientModel.Primitives;
using System.Text.Json;

namespace Statnice.Infrastructure.Ai;

/// <summary>
/// Reads the <c>cost</c> OpenRouter adds to the OpenAI-compatible <c>usage</c> object of every response: what it
/// charged for the call, in credits (US dollars). The OpenAI SDK has no property for it, and
/// Microsoft.Extensions.AI's adapters drop it (ADR-0001's known risk), but the SDK's models keep the JSON
/// properties they do not know, so writing the SDK's usage object back to JSON gives it back.
/// </summary>
internal static class OpenRouterUsage
{
    /// <summary>The <c>cost</c> of the SDK's usage object (e.g. <c>ChatTokenUsage</c>), or <c>null</c> when it has none.</summary>
    public static decimal? ReadCost<T>(T? usage)
        where T : IPersistableModel<T>
    {
        if (usage is null)
        {
            return null;
        }

        using var json = JsonDocument.Parse(ModelReaderWriter.Write(usage));
        return json.RootElement.ValueKind == JsonValueKind.Object
            && json.RootElement.TryGetProperty("cost", out var cost)
            && cost.ValueKind == JsonValueKind.Number
            && cost.TryGetDecimal(out var value)
            && value >= 0
                ? value
                : null;
    }
}
