using Microsoft.ML.Tokenizers;
using Statnice.Application.Documents.Processing;

namespace Statnice.Infrastructure.Documents;

/// <summary>
/// Counts tokens with cl100k_base, the encoding of OpenAI's text-embedding-3 models. For other
/// embedding models it is an approximation, which is enough to bound chunk lengths.
/// </summary>
internal sealed class TiktokenTokenCounter : ITokenCounter
{
    private readonly Tokenizer _tokenizer = TiktokenTokenizer.CreateForEncoding("cl100k_base");

    public int CountTokens(string text) => _tokenizer.CountTokens(text);
}
