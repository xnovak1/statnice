import { http, HttpResponse } from 'msw'
import type { QuizEvaluation, QuizQuestion } from '../api/client'
import { stubChallenges } from './captchaHandlers'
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

/** How a quiz stub answers: `holdUntil` delays every response until it resolves; the first `refuseCaptchas` requests are refused. */
export type QuizStubOptions = { holdUntil?: Promise<void>; refuseCaptchas?: number }

/**
 * Stubs `POST /api/quiz/questions` with the given responses, one per request (the last one repeats); a
 * response is a question or a problem. It also stubs `GET /api/captcha/challenge` (see `stubChallenges`).
 * `requests` holds the bodies without their `captcha`, which is in `captchas` (`null` when left out); the first
 * `refuseCaptchas` requests are refused with 403 `captchaFailed`, as the backend refuses an invalid solution.
 */
export function stubQuizQuestions(
  responses: (QuizQuestion | Problem)[],
  options: QuizStubOptions = {},
) {
  const challenges = stubChallenges()
  return { ...stubQuiz('/api/quiz/questions', responses, options), challenges }
}

/** The body the quiz sends to have an answer evaluated. */
export type EvaluationRequest = { question: string; chunkIds: string[]; answer: string }

/** Stubs `POST /api/quiz/evaluations` like {@link stubQuizQuestions}, but not the challenges. */
export function stubQuizEvaluations(
  responses: (QuizEvaluation | Problem)[],
  options: QuizStubOptions = {},
) {
  return stubQuiz<EvaluationRequest>('/api/quiz/evaluations', responses, options)
}

function stubQuiz<Body = unknown>(
  path: string,
  responses: (QuizQuestion | QuizEvaluation | Problem)[],
  { holdUntil, refuseCaptchas = 0 }: QuizStubOptions,
) {
  const requests: Body[] = []
  const captchas: (string | null)[] = []
  server.use(
    http.post(path, async ({ request }) => {
      const { captcha, ...body } = (await request.json()) as { captcha?: string | null }
      captchas.push(captcha ?? null)
      if (captchas.length <= refuseCaptchas) return problem({ status: 403, code: 'captchaFailed' })
      requests.push(body as Body)
      const response = responses[Math.min(requests.length, responses.length) - 1]
      if (holdUntil) await holdUntil
      return 'code' in response ? problem(response) : HttpResponse.json(response)
    }),
  )
  return { requests, captchas }
}

/** A promise to hold responses with, and the function that releases them. */
export function held() {
  let release = () => {}
  const until = new Promise<void>((resolve) => (release = resolve))
  return { until, release: () => release() }
}
