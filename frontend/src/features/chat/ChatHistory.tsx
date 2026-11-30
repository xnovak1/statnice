import { strings } from '../../strings'
import type { Conversation } from './conversationStorage'

/**
 * The sidebar of past conversations stored in this browser (F8), newest first, each named by its first
 * question: start a new conversation, reopen one, or clear them all.
 */
export function ChatHistory({
  conversations,
  currentId,
  onNew,
  onOpen,
  onClear,
}: {
  conversations: Conversation[]
  currentId: string
  onNew: () => void
  onOpen: (id: string) => void
  onClear: () => void
}) {
  return (
    <aside className="flex flex-col gap-3 md:sticky md:top-6 md:w-64 md:shrink-0">
      <button
        type="button"
        onClick={onNew}
        className="rounded-lg border border-indigo-200 bg-indigo-50 px-3 py-2 text-left font-medium text-indigo-800 hover:border-indigo-400 hover:bg-indigo-100"
      >
        <span aria-hidden="true">+ </span>
        {strings.chat.newConversation}
      </button>
      <nav
        aria-label={strings.chat.history}
        className="flex flex-col gap-1 rounded-lg border border-slate-200 bg-white p-2 shadow-sm"
      >
        <h2 className="px-2 py-1 text-xs font-semibold tracking-wide text-slate-500 uppercase">
          {strings.chat.history}
        </h2>
        {conversations.length === 0 ? (
          <p className="px-2 py-1 text-sm text-slate-500">{strings.chat.historyEmpty}</p>
        ) : (
          <ul className="flex max-h-72 flex-col gap-0.5 overflow-y-auto md:max-h-[60vh]">
            {conversations.map((conversation) => {
              const current = conversation.id === currentId
              return (
                <li key={conversation.id}>
                  <button
                    type="button"
                    aria-current={current ? 'true' : undefined}
                    onClick={() => onOpen(conversation.id)}
                    title={conversation.turns[0].question}
                    className={`w-full truncate rounded-md px-2 py-1.5 text-left text-sm ${current ? 'bg-slate-100 font-medium text-slate-900' : 'text-slate-700 hover:bg-slate-50'}`}
                  >
                    {conversation.turns[0].question}
                  </button>
                </li>
              )
            })}
          </ul>
        )}
      </nav>
      <button
        type="button"
        onClick={onClear}
        disabled={conversations.length === 0}
        className="self-start rounded-md px-2 py-1 text-sm text-slate-600 hover:text-red-700 disabled:cursor-not-allowed disabled:text-slate-300"
      >
        {strings.chat.clearHistory}
      </button>
      <p className="text-xs text-slate-500">{strings.chat.historyNote}</p>
    </aside>
  )
}
