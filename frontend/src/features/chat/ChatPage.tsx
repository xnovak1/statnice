import { type FormEvent, useState } from 'react'
import type { Citation } from '../../api/client'
import { strings } from '../../strings'
import { TopicSelect } from '../topics/TopicSelect'
import { CitationViewer } from '../viewer/CitationViewer'
import { Answer } from './Answer'
import { citationLabel } from './citationLabel'
import { maxQuestionLength } from './answerStream'
import { askAgainAt } from './askAgainAt'
import { ChatHistory } from './ChatHistory'
import { useConversation } from './useConversation'

/**
 * The chat (F1, F4, F5, F8): ask questions and follow-ups, optionally limited to one exam topic, and read
 * the streamed answers with their citations, each of which opens the cited passage in the viewer. Past
 * conversations are kept in this browser and listed beside the chat.
 */
export function ChatPage() {
  const [draft, setDraft] = useState('')
  const chat = useConversation()
  const [topicId, setTopicId] = useState<string | null>(chat.current.topicId)
  const [openCitation, setOpenCitation] = useState<Citation | null>(null)
  const busy = chat.pending !== null
  const turns: TurnProps[] = [
    ...chat.current.turns.map((turn) => ({
      ...turn,
      status: turn.error === null ? ('done' as const) : ('failed' as const),
    })),
    ...(chat.pending === null ? [] : [{ ...chat.pending, error: null }]),
  ]
  const canAsk = draft.trim().length > 0 && !busy

  function submit(event: FormEvent) {
    event.preventDefault()
    if (!canAsk) return
    void chat.ask(draft.trim(), topicId)
    setDraft('')
  }

  function startNew() {
    chat.start()
    setTopicId(null)
  }

  function open(id: string) {
    chat.open(id)
    setTopicId(chat.conversations.find((c) => c.id === id)?.topicId ?? null)
  }

  function clearHistory() {
    chat.clearHistory()
    setTopicId(null)
  }

  return (
    <div className="mx-auto flex max-w-6xl flex-col gap-6 px-4 py-8 md:flex-row md:items-start md:py-12">
      <ChatHistory
        conversations={chat.conversations}
        currentId={chat.current.id}
        onNew={startNew}
        onOpen={open}
        onClear={clearHistory}
      />

      <main className="flex min-w-0 flex-1 flex-col gap-6">
        <header>
          <h1 className="text-3xl font-bold tracking-tight text-slate-900">
            {strings.chat.heading}
          </h1>
          <p className="mt-2 text-slate-600">{strings.chat.intro}</p>
        </header>

        {turns.length > 0 && (
          <section className="flex flex-col gap-4">
            {/* Keyed by position, so a turn keeps its elements when its answer finishes. */}
            {turns.map((turn, index) => (
              <TurnView key={index} {...turn} onOpenCitation={setOpenCitation} />
            ))}
          </section>
        )}

        <CitationViewer
          citation={openCitation}
          label={openCitation === null ? '' : citationLabel(openCitation)}
          onClose={() => setOpenCitation(null)}
        />

        <form onSubmit={submit} className="flex flex-col gap-2">
          <label htmlFor="question" className="font-medium text-slate-900">
            {strings.chat.question}
          </label>
          <textarea
            id="question"
            value={draft}
            maxLength={maxQuestionLength}
            rows={3}
            placeholder={strings.chat.placeholder}
            onChange={(event) => setDraft(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter' && !event.shiftKey) submit(event)
            }}
            className="rounded-lg border border-slate-300 bg-white px-3 py-2 shadow-sm focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200 focus:outline-none"
          />
          <div className="flex flex-wrap items-center justify-between gap-2">
            <TopicSelect topicId={topicId} onChange={setTopicId} />
            <button
              type="submit"
              disabled={!canAsk}
              className="rounded-lg bg-indigo-600 px-4 py-2 font-medium text-white shadow-sm hover:bg-indigo-700 disabled:cursor-not-allowed disabled:bg-slate-300"
            >
              {strings.chat.ask}
            </button>
          </div>
        </form>
      </main>
    </div>
  )
}

type TurnProps = {
  question: string
  answer: string
  citations: Citation[]
  status: 'waiting' | 'streaming' | 'done' | 'failed'
  error: string | null
  retryAt?: number | null
}

/** One question and its answer: still `waiting` or `streaming`, or finished (`done` or `failed`). */
function TurnView({
  question,
  answer,
  citations,
  status,
  error,
  retryAt,
  onOpenCitation,
}: TurnProps & { onOpenCitation: (citation: Citation) => void }) {
  return (
    <>
      <div className="self-end rounded-2xl rounded-br-sm bg-indigo-600 px-4 py-2 whitespace-pre-wrap text-white">
        <span className="sr-only">{strings.chat.you}: </span>
        {question}
      </div>
      {status === 'waiting' && (
        <p
          role="status"
          className="flex items-center gap-2 self-start rounded-2xl rounded-bl-sm border border-slate-200 bg-white px-4 py-3 text-slate-500"
        >
          <span aria-hidden="true" className="flex gap-1">
            <span className="h-2 w-2 animate-bounce rounded-full bg-slate-400 [animation-delay:-0.3s]" />
            <span className="h-2 w-2 animate-bounce rounded-full bg-slate-400 [animation-delay:-0.15s]" />
            <span className="h-2 w-2 animate-bounce rounded-full bg-slate-400" />
          </span>
          <span className="sr-only">{strings.chat.typing}</span>
        </p>
      )}
      {answer.length > 0 && (
        <article
          aria-label={strings.chat.answer}
          aria-busy={status === 'streaming'}
          className="self-start rounded-2xl rounded-bl-sm border border-slate-200 bg-white px-4 py-3 leading-relaxed text-slate-900 shadow-sm"
        >
          <Answer text={answer} citations={citations} onOpenCitation={onOpenCitation} />
        </article>
      )}
      {status === 'failed' && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
          {describeError(error, retryAt ?? null)}
        </p>
      )}
    </>
  )
}

function describeError(code: string | null, retryAt: number | null): string {
  switch (code) {
    case 'rateLimited':
      return strings.chat.errors.rateLimited(retryAt === null ? null : askAgainAt(retryAt))
    case 'dailyCapReached':
      return strings.chat.errors.dailyCapReached
    case 'providerError':
      return strings.chat.errors.providerError
    case 'emptyQuestion':
      return strings.chat.errors.emptyQuestion
    case 'questionTooLong':
      return strings.chat.errors.questionTooLong(maxQuestionLength)
    case 'unknownTopic':
      return strings.chat.errors.unknownTopic
    case 'invalidHistory':
      return strings.chat.errors.invalidHistory
    case 'captchaFailed':
      return strings.chat.errors.captchaFailed
    default:
      return strings.chat.errors.failed
  }
}
