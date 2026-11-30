import { http, HttpResponse } from 'msw'
import type { QuizEvaluation, QuizQuestion } from '../api/client'
import { server } from './server'

export const matrixQuestion: QuizQuestion = {
  question: 'Co je matice?',
  chunkIds: ['0198c3a4-0000-7000-8000-0000000000c1', '0198c3a4-0000-7000-8000-0000000000c2'],
}

export const graphQuestion: QuizQuestion = {
  question: 'Co je graf?',
  chunkIds: ['0198c3a4-0000-7000-8000-0000000000c3'],
}

/** A problem response like the backend's, with its machine-readable `code`. */
export type Problem = { status: number; code: string; retryAt?: string }

const problem = ({ status, ...rest }: Problem) =>
  HttpResponse.json(
    { title: rest.code, status, ...rest },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  )

/**
 * Stubs `POST /api/quiz/questions` with the given responses, one per request (the last one repeats); a
 * response is a question or a problem. `holdUntil` delays every response until it resolves.
 */
export function stubQuizQuestions(
  responses: (QuizQuestion | Problem)[],
  { holdUntil }: { holdUntil?: Promise<void> } = {},
) {
  const requests: unknown[] = []
  server.use(
    http.post('/api/quiz/questions', async ({ request }) => {
      requests.push(await request.json())
      const response = responses[Math.min(requests.length, responses.length) - 1]
      if (holdUntil) await holdUntil
      return 'code' in response ? problem(response) : HttpResponse.json(response)
    }),
  )
  return { requests }
}

/** The body the quiz sends to have an answer evaluated. */
export type EvaluationRequest = { question: string; chunkIds: string[]; answer: string }

/** Stubs `POST /api/quiz/evaluations` like {@link stubQuizQuestions}. */
export function stubQuizEvaluations(
  responses: (QuizEvaluation | Problem)[],
  { holdUntil }: { holdUntil?: Promise<void> } = {},
) {
  const requests: EvaluationRequest[] = []
  server.use(
    http.post('/api/quiz/evaluations', async ({ request }) => {
      requests.push((await request.json()) as EvaluationRequest)
      const response = responses[Math.min(requests.length, responses.length) - 1]
      if (holdUntil) await holdUntil
      return 'code' in response ? problem(response) : HttpResponse.json(response)
    }),
  )
  return { requests }
}

/** A promise to hold responses with, and the function that releases them. */
export function held() {
  let release = () => {}
  const until = new Promise<void>((resolve) => (release = resolve))
  return { until, release: () => release() }
}
