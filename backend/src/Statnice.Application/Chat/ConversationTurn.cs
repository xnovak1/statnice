namespace Statnice.Application.Chat;

/// <summary>
/// An earlier question of the conversation and the answer it got (F1, F8). The server stores no
/// conversation: the asker's browser sends the earlier turns with each question, so they are untrusted.
/// </summary>
public sealed record ConversationTurn(string Question, string Answer);
