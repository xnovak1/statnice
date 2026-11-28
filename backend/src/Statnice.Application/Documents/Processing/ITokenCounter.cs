namespace Statnice.Application.Documents.Processing;

/// <summary>Counts tokens the way the embedding model does, so chunk lengths are measured in tokens.</summary>
public interface ITokenCounter
{
    int CountTokens(string text);
}
