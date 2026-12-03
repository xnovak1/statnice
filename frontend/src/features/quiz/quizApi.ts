import { api, type QuizEvaluation, type QuizQuestion } from '../../api/client'
import { AnswerRequestError } from '../chat/answerStream'

/** The longest answer the backend accepts, in characters. */
export const maxAnswerLength = 2000

/** The most chunk ids the backend accepts to avoid; the latest ones of the quiz are sent. */
export const maxExcludedChunks = 50

/**
 * Asks for a new quiz question (L1), from the topic's documents when `topicId` is set, avoiding the
 * chunks already used in this quiz (`usedChunkIds`, oldest first) while others exist, with a visitor's
 * CAPTCHA solution (L2; `undefined` for the admin). Rejects with an {@link AnswerRequestError} carrying the
 * problem's `code` (and `retryAt` for a limit) when no question comes back.
 */
export async function generateQuestion(
  topicId: string | null,
  usedChunkIds: string[],
  captcha: string | undefined,
  signal?: AbortSignal,
): Promise<QuizQuestion> {
  const excludeChunkIds = usedChunkIds.slice(-maxExcludedChunks)
  const body =
    topicId === null ? { excludeChunkIds, captcha } : { topicId, excludeChunkIds, captcha }
  const { data, error } = await api.POST('/api/quiz/questions', { body, signal })
  if (data === undefined) throw AnswerRequestError.fromProblem(error)
  return data
}

/**
 * Has the answer to a quiz question evaluated; the question and its chunk ids go back as they came, with a
 * visitor's CAPTCHA solution.
 */
export async function evaluateAnswer(
  question: QuizQuestion,
  answer: string,
  captcha: string | undefined,
  signal?: AbortSignal,
): Promise<QuizEvaluation> {
  const { data, error } = await api.POST('/api/quiz/evaluations', {
    body: { question: question.question, chunkIds: question.chunkIds, answer, captcha },
    signal,
  })
  if (data === undefined) throw AnswerRequestError.fromProblem(error)
  return data
}
