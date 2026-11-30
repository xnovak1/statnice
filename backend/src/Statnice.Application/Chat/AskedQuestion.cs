using Statnice.Application.Captcha;

namespace Statnice.Application.Chat;

/// <summary>
/// A question as the asker sent it (F1, F8): who sent it (the admin, or a visitor with their CAPTCHA solution, L2),
/// its <paramref name="Text"/>, the earlier turns of the conversation (oldest first) and the exam topic to limit it
/// to, or <c>null</c> for every document. It comes from the browser, so nothing about it is trusted until
/// <see cref="AskQuestionHandler.CheckAsync"/> has accepted it.
/// </summary>
public sealed record AskedQuestion(
    Requester Requester, string? Text, IReadOnlyList<ConversationTurn?> History, Guid? TopicId = null);
