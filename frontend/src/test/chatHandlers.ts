import { http, HttpResponse } from 'msw'
import type { AnswerCitations, Citation } from '../api/client'
import { stubChallenges } from './captchaHandlers'
import { server } from './server'

export type StreamedEvent = { type: string; data: unknown }

export const matrixCitation: Citation = {
  number: 1,
  documentId: '0198c3a4-0000-7000-8000-000000000001',
  documentName: 'Lineární algebra.pdf',
  documentFormat: 'pdf',
  page: 3,
  heading: 'Matice',
  regions: [{ page: 3, x: 72, y: 100, width: 200, height: 12 }],
  anchors: [],
}

/** A citation of an HTML document: a section and the anchors of its elements, no page. */
export const treesCitation: Citation = {
  number: 1,
  documentId: '0198c3a4-0000-7000-8000-000000000004',
  documentName: 'Grafy.html',
  documentFormat: 'html',
  page: null,
  heading: 'Stromy',
  regions: [],
  anchors: ['a3', 'a4'],
}

export const delta = (text: string): StreamedEvent => ({ type: 'delta', data: { text } })
export const citations = (list: Citation[]): StreamedEvent => ({
  type: 'citations',
  data: { citations: list } satisfies AnswerCitations,
})
export const done: StreamedEvent = { type: 'done', data: {} }
export const providerError: StreamedEvent = { type: 'error', data: { code: 'providerError' } }

/**
 * Stubs `POST /api/chat` with an SSE stream of the given events, written like the backend writes them, and
 * `GET /api/captcha/challenge` (see `stubChallenges`). Events after `holdBefore` wait until `release()` is
 * called, so a test can look at the page mid-stream. The first `refuseCaptchas` requests are refused with
 * 403 `captchaFailed`, as the backend refuses an expired or invalid solution.
 */
export function stubAnswer(
  events: StreamedEvent[],
  { holdBefore, refuseCaptchas = 0 }: { holdBefore?: number; refuseCaptchas?: number } = {},
) {
  const challenges = stubChallenges()
  /** The `captcha` of each request, `null` when it was left out. */
  const captchas: (string | null)[] = []
  const questions: string[] = []
  /** The `topicId` of each request, `null` when it was left out. */
  const topicIds: (string | null)[] = []
  /** The earlier turns each request sent, `[]` when it sent none. */
  const histories: { question: string; answer: string }[][] = []
  let release = () => {}
  const held = new Promise<void>((resolve) => (release = resolve))

  server.use(
    http.post('/api/chat', async ({ request }) => {
      const body = (await request.json()) as {
        question: string
        topicId?: string | null
        history?: { question: string; answer: string }[] | null
        captcha?: string | null
      }
      captchas.push(body.captcha ?? null)
      if (captchas.length <= refuseCaptchas) {
        return HttpResponse.json(
          { status: 403, code: 'captchaFailed' },
          { status: 403, headers: { 'Content-Type': 'application/problem+json' } },
        )
      }
      questions.push(body.question)
      topicIds.push(body.topicId ?? null)
      histories.push(body.history ?? [])
      const encoder = new TextEncoder()
      const stream = new ReadableStream<Uint8Array>({
        async start(controller) {
          for (const [index, event] of events.entries()) {
            if (index === holdBefore) await held
            controller.enqueue(
              encoder.encode(`event: ${event.type}\ndata: ${JSON.stringify(event.data)}\n\n`),
            )
          }
          controller.close()
        },
      })
      return new HttpResponse(stream, { headers: { 'Content-Type': 'text/event-stream' } })
    }),
  )
  return { questions, topicIds, histories, captchas, challenges, release: () => release() }
}

/** Stubs `POST /api/chat` with a failed response that never starts a stream. */
export function stubAnswerFailure(status: number, body?: unknown) {
  stubChallenges()
  server.use(
    http.post('/api/chat', () =>
      body === undefined
        ? new HttpResponse(null, { status })
        : HttpResponse.json(body, {
            status,
            headers: { 'Content-Type': 'application/problem+json' },
          }),
    ),
  )
}
