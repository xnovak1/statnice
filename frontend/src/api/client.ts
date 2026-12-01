import createClient from 'openapi-fetch'
import type { components, paths } from './schema'

/**
 * Typed client for the backend, generated from its OpenAPI document (`npm run generate:api`).
 * The API is always on the same origin under /api: Vite proxies it locally, nginx in production.
 */
export const api = createClient<paths>({
  baseUrl: window.location.origin,
  // Resolve fetch per request so test interceptors (MSW) and polyfills are honoured.
  fetch: (request) => globalThis.fetch(request),
})

export type SystemStatus = components['schemas']['SystemStatusResponse']
export type CurrentUser = components['schemas']['CurrentUserResponse']
export type LogInRequest = components['schemas']['LogInRequest']
export type Document = components['schemas']['DocumentResponse']
export type DocumentDetails = components['schemas']['DocumentDetailsResponse']
export type AdminDocument = components['schemas']['AdminDocumentResponse']
export type DocumentStatus = components['schemas']['DocumentStatusResponse']
export type DocumentFailure = components['schemas']['DocumentFailureResponse']
export type Topic = components['schemas']['TopicResponse']
export type Citation = components['schemas']['CitationResponse']
export type AskQuestionRequest = components['schemas']['AskQuestionRequest']
export type ConversationTurnRequest = components['schemas']['ConversationTurnRequest']
export type AnswerDelta = components['schemas']['AnswerDeltaEvent']
export type AnswerCitations = components['schemas']['AnswerCitationsEvent']
export type AnswerError = components['schemas']['AnswerErrorEvent']
export type Challenge = components['schemas']['ChallengeResponse']
export type QuizQuestion = components['schemas']['QuizQuestionResponse']
export type QuizEvaluation = components['schemas']['QuizEvaluationResponse']
export type QuizVerdict = components['schemas']['QuizVerdictResponse']

/** Where a document's file is downloaded from; a plain link, so the browser handles the download. */
export const documentFileUrl = (id: string) => `/api/documents/${id}/file`
