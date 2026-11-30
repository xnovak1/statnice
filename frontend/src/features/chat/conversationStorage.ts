import type { Citation } from '../../api/client'

/** A finished question and its answer, as the chat shows it: with its citations, or why it failed. */
export type Turn = {
  question: string
  answer: string
  citations: Citation[]
  /** The machine-readable reason the answer failed, e.g. `providerError`; `null` when it is complete. */
  error: string | null
  /** For a limit error (e.g. `rateLimited`): when the visitor may ask again, in milliseconds since the epoch. */
  retryAt?: number | null
  /** When the answer finished, in milliseconds since the epoch. */
  answeredAt: number
}

/** A conversation of the chat (F8): its turns, oldest first, and the exam topic it was last asked in. */
export type Conversation = {
  id: string
  topicId: string | null
  turns: Turn[]
}

const key = 'statnice.conversations'

/** The most conversations kept; the oldest are dropped, so the browser's storage does not fill up. */
export const maxStoredConversations = 50

/**
 * The stored conversations, most recently answered first. Conversations live only in this browser's
 * `localStorage` (F8): the server never stores them. Unreadable or unavailable storage reads as empty.
 */
export function loadConversations(): Conversation[] {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(key) ?? '[]')
    return Array.isArray(stored) ? (stored as unknown[]).filter(isConversation).sort(byLatest) : []
  } catch {
    return []
  }
}

/** Stores a conversation, replacing the earlier version of it, and returns the stored conversations. */
export function saveConversation(conversation: Conversation): Conversation[] {
  const conversations = [
    conversation,
    ...loadConversations().filter((c) => c.id !== conversation.id),
  ]
    .sort(byLatest)
    .slice(0, maxStoredConversations)
  try {
    localStorage.setItem(key, JSON.stringify(conversations))
  } catch {
    // Storage is full or unavailable: the conversation still works, it is just not kept.
  }
  return conversations
}

/** Removes every stored conversation. */
export function clearConversations(): void {
  try {
    localStorage.removeItem(key)
  } catch {
    // Unavailable storage holds nothing to clear.
  }
}

const lastAnsweredAt = (conversation: Conversation) => conversation.turns.at(-1)?.answeredAt ?? 0

const byLatest = (a: Conversation, b: Conversation) => lastAnsweredAt(b) - lastAnsweredAt(a)

function isConversation(value: unknown): value is Conversation {
  const conversation = value as Partial<Conversation> | null
  return (
    typeof conversation?.id === 'string' &&
    Array.isArray(conversation.turns) &&
    conversation.turns.length > 0 &&
    conversation.turns.every(
      (turn) =>
        typeof turn?.question === 'string' &&
        typeof turn.answer === 'string' &&
        Array.isArray(turn.citations) &&
        typeof turn.answeredAt === 'number',
    )
  )
}
