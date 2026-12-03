import type {
  AnswerCitations,
  AnswerDelta,
  AnswerError,
  AskQuestionRequest,
} from '../../api/client'

/** The events of `POST /api/chat`, in the order they arrive: deltas, then citations, then done (or error). */
export type AnswerEvent =
  | { type: 'delta'; data: AnswerDelta }
  | { type: 'citations'; data: AnswerCitations }
  | { type: 'done' }
  | { type: 'error'; data: AnswerError }

/**
 * Why the question was not answered at all: the `code` of a rejection, or `failed` for anything else.
 * A limit (e.g. `rateLimited`) also says when the visitor may ask again, as `retryAt` (ms since the epoch).
 */
export class AnswerRequestError extends Error {
  readonly code: string
  readonly retryAt: number | null

  constructor(code: string, retryAt: number | null = null) {
    super(`The question was not answered: ${code}`)
    this.code = code
    this.retryAt = retryAt
  }

  /** From a problem response's body: its `code` (`failed` without one) and `retryAt`. */
  static fromProblem(problem: unknown): AnswerRequestError {
    const { code, retryAt } = (problem ?? {}) as { code?: unknown; retryAt?: unknown }
    const at = typeof retryAt === 'string' ? Date.parse(retryAt) : NaN
    return new AnswerRequestError(
      typeof code === 'string' ? code : 'failed',
      Number.isNaN(at) ? null : at,
    )
  }
}

/** The longest question the backend accepts, in characters. */
export const maxQuestionLength = 2000

/**
 * Asks a question, from the documents of `topicId` or of all topics when it is `null`, and calls
 * `onEvent` for each Server-Sent Event of the answer. `EventSource` cannot POST, so the stream is
 * read with fetch. Rejects with an {@link AnswerRequestError} when no stream starts.
 */
export async function streamAnswer(
  request: AskQuestionRequest,
  onEvent: (event: AnswerEvent) => void,
  signal?: AbortSignal,
): Promise<void> {
  const response = await globalThis.fetch('/api/chat', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'text/event-stream' },
    body: JSON.stringify(request),
    signal,
  })
  if (!response.ok || !response.body) {
    throw await rejectionOf(response)
  }

  const reader = response.body.pipeThrough(new TextDecoderStream()).getReader()
  let buffer = ''
  for (;;) {
    const { value, done } = await reader.read()
    if (done) break
    buffer += value.replace(/\r\n?/g, '\n')
    let end: number
    while ((end = buffer.indexOf('\n\n')) >= 0) {
      const event = parseEvent(buffer.slice(0, end))
      buffer = buffer.slice(end + 2)
      if (event) onEvent(event)
    }
  }
}

async function rejectionOf(response: Response): Promise<AnswerRequestError> {
  try {
    return AnswerRequestError.fromProblem(await response.json())
  } catch {
    return new AnswerRequestError('failed')
  }
}

/** One event block of the stream: `event:` and `data:` lines (see the SSE specification). */
function parseEvent(block: string): AnswerEvent | null {
  let type = 'message'
  const data: string[] = []
  for (const line of block.split('\n')) {
    const colon = line.indexOf(':')
    if (colon === 0) continue // a comment
    const field = colon < 0 ? line : line.slice(0, colon)
    const value = colon < 0 ? '' : line.slice(colon + 1).replace(/^ /, '')
    if (field === 'event') type = value
    if (field === 'data') data.push(value)
  }
  const payload = data.length > 0 ? JSON.parse(data.join('\n')) : {}
  switch (type) {
    case 'delta':
    case 'citations':
    case 'error':
      return { type, data: payload } as AnswerEvent
    case 'done':
      return { type }
    default:
      return null
  }
}
