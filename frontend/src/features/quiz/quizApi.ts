import { api, type QuizEvaluation, type QuizQuestion } from '../../api/client'
import { AnswerRequestError } from '../chat/answerStream'

/** The longest answer the backend accepts, in characters. */
export const maxAnswerLength = 2000

/**
 * Asks for a new quiz question (L1). Rejects with an {@link AnswerRequestError} carrying the problem's
 * `code` (and `retryAt` for a limit) when no question comes back.
 */
export async function generateQuestion(signal?: AbortSignal): Promise<QuizQuestion> {
  const { data, error } = await api.POST('/api/quiz/questions', { body: {}, signal })
  if (data === undefined) throw AnswerRequestError.fromProblem(error)
  return data
}

/** Has the answer to a quiz question evaluated; the question and its chunk ids go back as they came. */
export async function evaluateAnswer(
  question: QuizQuestion,
  answer: string,
  signal?: AbortSignal,
): Promise<QuizEvaluation> {
  const { data, error } = await api.POST('/api/quiz/evaluations', {
    body: { question: question.question, chunkIds: question.chunkIds, answer },
    signal,
  })
  if (data === undefined) throw AnswerRequestError.fromProblem(error)
  return data
}
