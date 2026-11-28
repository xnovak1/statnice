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
