import { type FormEvent, useState } from 'react'
import type { Citation } from '../../api/client'
import { strings } from '../../strings'
import { TopicSelect } from '../topics/TopicSelect'
import { CitationViewer } from '../viewer/CitationViewer'
import { Answer } from './Answer'
import { citationLabel } from './citationLabel'
import { maxQuestionLength } from './answerStream'
import { useAnswer } from './useAnswer'

/**
 * The chat (F1, F4, F5): ask a question, optionally limited to one exam topic, and read the streamed
 * answer with its citations, each of which opens the cited passage in the viewer.
 */
export function ChatPage() {
  const [draft, setDraft] = useState('')
  const [topicId, setTopicId] = useState<string | null>(null)
  const answer = useAnswer()
  const [openCitation, setOpenCitation] = useState<Citation | null>(null)
  const busy = answer.status === 'waiting' || answer.status === 'streaming'
  const canAsk = draft.trim().length > 0 && !busy

  function submit(event: FormEvent) {
    event.preventDefault()
    if (!canAsk) return
    void answer.ask(draft.trim(), topicId)
    setDraft('')
  }

  return (
    <main className="mx-auto flex max-w-3xl flex-col gap-6 px-4 py-12">
      <header>
        <h1 className="text-3xl font-bold tracking-tight text-slate-900">{strings.chat.heading}</h1>
        <p className="mt-2 text-slate-600">{strings.chat.intro}</p>
      </header>

      {answer.question !== null && (
        <section className="flex flex-col gap-4">
          <div className="self-end rounded-2xl rounded-br-sm bg-indigo-600 px-4 py-2 text-white">
            <span className="sr-only">{strings.chat.you}: </span>
            {answer.question}
          </div>
          {answer.status === 'waiting' && (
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
          {answer.text.length > 0 && (
            <article
              aria-label={strings.chat.answer}
              aria-busy={busy}
              className="self-start rounded-2xl rounded-bl-sm border border-slate-200 bg-white px-4 py-3 leading-relaxed text-slate-900 shadow-sm"
            >
              <Answer
                text={answer.text}
                citations={answer.citations}
                onOpenCitation={setOpenCitation}
              />
            </article>
          )}
          {answer.status === 'failed' && (
            <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
              {describeError(answer.error)}
            </p>
          )}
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
  )
}

function describeError(code: string | null): string {
  switch (code) {
    case 'providerError':
      return strings.chat.errors.providerError
    case 'emptyQuestion':
      return strings.chat.errors.emptyQuestion
    case 'questionTooLong':
      return strings.chat.errors.questionTooLong(maxQuestionLength)
    case 'unknownTopic':
      return strings.chat.errors.unknownTopic
    default:
      return strings.chat.errors.failed
  }
}
