using Microsoft.Extensions.AI;

namespace Statnice.Application.Usage;

/// <summary>
/// How the AI adapters pass on what the provider charged for a call: in the <c>AdditionalProperties</c> of the
/// chat response update that carries the usage, or of the generated embeddings, under
/// <see cref="PropertyName"/>, as a <see cref="decimal"/> in OpenRouter credits (US dollars).
/// </summary>
public static class ProviderCost
{
    public const string PropertyName = "cost";

    /// <summary>The cost reported in <paramref name="properties"/>, or <c>null</c> when there is none.</summary>
    public static decimal? Read(AdditionalPropertiesDictionary? properties) =>
        properties is not null && properties.TryGetValue(PropertyName, out var value) && value is decimal cost ? cost : null;
}
