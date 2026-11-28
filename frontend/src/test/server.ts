import { setupServer } from 'msw/node'

/** MSW server for component tests; each test registers the API responses it needs. */
export const server = setupServer()
