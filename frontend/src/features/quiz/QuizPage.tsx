import { type FormEvent, useEffect, useRef, useState } from 'react'
import type { Citation, QuizEvaluation, QuizQuestion, QuizVerdict } from '../../api/client'
import { strings } from '../../strings'
import { useCaptcha } from '../captcha/useCaptcha'
import { Answer } from '../chat/Answer'
import { AnswerRequestError } from '../chat/answerStream'
import { askAgainAt } from '../chat/askAgainAt'
import { citationLabel } from '../chat/citationLabel'
import { TopicSelect } from '../topics/TopicSelect'
import { CitationViewer } from '../viewer/CitationViewer'
import { evaluateAnswer, generateQuestion, maxAnswerLength } from './quizApi'

/** Where the quiz is: nothing asked yet, a question coming, answered, being evaluated, or evaluated. */
type Stage =
  | { kind: 'idle' }
  | { kind: 'generating' }
  | { kind: 'question'; question: QuizQuestion }
  | { kind: 'evaluating'; question: QuizQuestion; answer: string }
  | { kind: 'evaluated'; question: QuizQuestion; answer: string; evaluation: QuizEvaluation }

/**
 * Why the last request failed: the problem's `code` (`failed` for anything else), when to try again,
 * and whether the quiz was limited to a topic.
 */
type Failure = { code: string; retryAt: number | null; withTopic: boolean }

/**
 * Quiz mode (L1): the visitor gets a question generated from the documents, answers it in free text and
 * reads the evaluation, whose citations open the cited passages in the viewer. The quiz can be limited to
 * one exam topic, and each question avoids the passages already used in it. The score lives only in this
 * page's state: the server stores no quiz, and the browser keeps none either. A visitor's requests carry a
 * CAPTCHA solution (L2), retried once with a new one when the server refuses it.
 */
export function QuizPage() {
  const [stage, setStage] = useState<Stage>({ kind: 'idle' })
  const [draft, setDraft] = useState('')
  const [failure, setFailure] = useState<Failure | null>(null)
  const [score, setScore] = useState({ correct: 0, answered: 0 })
  const [openCitation, setOpenCitation] = useState<Citation | null>(null)
  const [topicId, setTopicId] = useState<string | null>(null)
  const usedChunkIds = useRef<string[]>([])
  const inFlight = useRef<AbortController | null>(null)
  const captcha = useCaptcha()

  useEffect(() => () => inFlight.current?.abort(), [])

  function begin(): AbortSignal {
    inFlight.current?.abort()
    inFlight.current = new AbortController()
    setFailure(null)
    return inFlight.current.signal
  }

  async function nextQuestion() {
    const signal = begin()
    setStage({ kind: 'generating' })
    setDraft('')
    try {
      const question = await captcha.send((solution) =>
        generateQuestion(topicId, usedChunkIds.current, solution, signal),
      )
      usedChunkIds.current = [...usedChunkIds.current, ...question.chunkIds]
      setStage({ kind: 'question', question })
    } catch (error) {
      if (signal.aborted) return
      setFailure(failureOf(error, topicId))
      setStage({ kind: 'idle' })
    }
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (stage.kind !== 'question' || draft.trim().length === 0) return
    const { question } = stage
    const answer = draft.trim()
    const signal = begin()
    setStage({ kind: 'evaluating', question, answer })
    try {
      const evaluation = await captcha.send((solution) =>
        evaluateAnswer(question, answer, solution, signal),
      )
      setStage({ kind: 'evaluated', question, answer, evaluation })
      setScore((s) => ({
        correct: s.correct + (evaluation.verdict === 'correct' ? 1 : 0),
        answered: s.answered + 1,
      }))
    } catch (error) {
      if (signal.aborted) return
      const failed = failureOf(error, topicId)
      setFailure(failed)
      // Without its passages the question cannot be evaluated: offer a new one. Otherwise the answer
      // stays in the box, so it can be sent again.
      setStage(
        failed.code === 'quizSourcesGone' ? { kind: 'idle' } : { kind: 'question', question },
      )
    }
  }

  const started = stage.kind !== 'idle' || score.answered > 0 || failure !== null
  const question = stage.kind === 'idle' || stage.kind === 'generating' ? null : stage.question

  return (
    <main className="mx-auto flex max-w-3xl flex-col gap-6 px-4 py-8 md:py-12">
      <header className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h1 className="text-3xl font-bold tracking-tight text-slate-900">
            {strings.quiz.heading}
          </h1>
          <p className="mt-2 text-slate-600">{strings.quiz.intro}</p>
        </div>
        {started && (
          <p className="rounded-full bg-slate-100 px-3 py-1 text-sm font-medium text-slate-700">
            {strings.quiz.score(score.correct, score.answered)}
          </p>
        )}
      </header>

      <TopicSelect topicId={topicId} onChange={setTopicId} />

      {stage.kind === 'idle' && (
        <div>
          <button
            type="button"
            onClick={() => void nextQuestion()}
            className="rounded-lg bg-indigo-600 px-4 py-2 font-medium text-white shadow-sm hover:bg-indigo-700"
          >
            {failure === null
              ? strings.quiz.start
              : failure.code === 'quizSourcesGone'
                ? strings.quiz.newQuestion
                : strings.quiz.retry}
          </button>
        </div>
      )}

      {stage.kind === 'generating' && <Pending text={strings.quiz.generating} />}

      {question !== null && (
        <section className="flex flex-col gap-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
          <div>
            <p className="text-sm font-medium text-indigo-700">{strings.quiz.question}</p>
            <h2 className="mt-1 text-xl font-semibold text-slate-900">{question.question}</h2>
          </div>

          {stage.kind === 'evaluated' ? (
            <>
              <div>
                <p className="text-sm font-medium text-slate-500">{strings.quiz.yourAnswer}</p>
                <p className="mt-1 whitespace-pre-wrap text-slate-800">{stage.answer}</p>
              </div>
              <article
                aria-label={strings.quiz.evaluation}
                className="flex flex-col gap-2 rounded-xl border border-slate-200 bg-slate-50 px-4 py-3 leading-relaxed text-slate-900"
              >
                <VerdictBadge verdict={stage.evaluation.verdict} />
                <div>
                  <Answer
                    text={stage.evaluation.feedback}
                    citations={stage.evaluation.citations}
                    onOpenCitation={setOpenCitation}
                  />
                </div>
              </article>
              <div>
                <button
                  type="button"
                  onClick={() => void nextQuestion()}
                  className="rounded-lg bg-indigo-600 px-4 py-2 font-medium text-white shadow-sm hover:bg-indigo-700"
                >
                  {strings.quiz.next}
                </button>
              </div>
            </>
          ) : (
            <form onSubmit={(event) => void submit(event)} className="flex flex-col gap-2">
              <label htmlFor="quiz-answer" className="font-medium text-slate-900">
                {strings.quiz.answer}
              </label>
              <textarea
                id="quiz-answer"
                value={stage.kind === 'evaluating' ? stage.answer : draft}
                disabled={stage.kind === 'evaluating'}
                maxLength={maxAnswerLength}
                rows={5}
                placeholder={strings.quiz.placeholder}
                onChange={(event) => setDraft(event.target.value)}
                className="rounded-lg border border-slate-300 bg-white px-3 py-2 shadow-sm focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200 focus:outline-none disabled:bg-slate-50 disabled:text-slate-500"
              />
              {stage.kind === 'evaluating' ? (
                <Pending text={strings.quiz.evaluating} />
              ) : (
                <div className="flex flex-wrap items-center justify-end gap-2">
                  <button
                    type="button"
                    onClick={() => void nextQuestion()}
                    className="rounded-lg border border-slate-300 bg-white px-4 py-2 font-medium text-slate-700 shadow-sm hover:bg-slate-50"
                  >
                    {strings.quiz.skip}
                  </button>
                  <button
                    type="submit"
                    disabled={draft.trim().length === 0}
                    className="rounded-lg bg-indigo-600 px-4 py-2 font-medium text-white shadow-sm hover:bg-indigo-700 disabled:cursor-not-allowed disabled:bg-slate-300"
                  >
                    {strings.quiz.submit}
                  </button>
                </div>
              )}
            </form>
          )}
        </section>
      )}

      {failure !== null && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
          {describeFailure(failure)}
        </p>
      )}

      <CitationViewer
        citation={openCitation}
        label={openCitation === null ? '' : citationLabel(openCitation)}
        onClose={() => setOpenCitation(null)}
      />
    </main>
  )
}

function Pending({ text }: { text: string }) {
  return (
    <p role="status" className="flex items-center gap-2 text-slate-500">
      <span
        aria-hidden="true"
        className="h-4 w-4 animate-spin rounded-full border-2 border-slate-300 border-t-indigo-600"
      />
      {text}
    </p>
  )
}

const verdictStyles: Record<QuizVerdict, string> = {
  correct: 'bg-emerald-100 text-emerald-800',
  partial: 'bg-amber-100 text-amber-800',
  incorrect: 'bg-red-100 text-red-800',
}

function VerdictBadge({ verdict }: { verdict: QuizVerdict }) {
  return (
    <span
      className={`self-start rounded-full px-3 py-1 text-sm font-semibold ${verdictStyles[verdict]}`}
    >
      {strings.quiz.verdicts[verdict]}
    </span>
  )
}

function failureOf(error: unknown, topicId: string | null): Failure {
  const withTopic = topicId !== null
  return error instanceof AnswerRequestError
    ? { code: error.code, retryAt: error.retryAt, withTopic }
    : { code: 'failed', retryAt: null, withTopic }
}

function describeFailure({ code, retryAt, withTopic }: Failure): string {
  switch (code) {
    case 'rateLimited':
      return strings.chat.errors.rateLimited(retryAt === null ? null : askAgainAt(retryAt))
    case 'dailyCapReached':
      return strings.chat.errors.dailyCapReached
    case 'providerError':
      return strings.chat.errors.providerError
    case 'emptyAnswer':
      return strings.quiz.errors.emptyAnswer
    case 'answerTooLong':
      return strings.quiz.errors.answerTooLong(maxAnswerLength)
    case 'invalidQuiz':
      return strings.quiz.errors.invalidQuiz
    case 'captchaFailed':
      return strings.quiz.errors.captchaFailed
    case 'unknownTopic':
      return strings.chat.errors.unknownTopic
    case 'noPassages':
      return withTopic ? strings.quiz.errors.noPassagesInTopic : strings.quiz.errors.noPassages
    case 'quizSourcesGone':
      return strings.quiz.errors.sourcesGone
    default:
      return strings.quiz.errors.failed
  }
}
