import { http, HttpResponse } from 'msw'
import type { CurrentUser } from '../api/client'
import { server } from './server'

/** Stubs who-am-I, plus log-in and log-out that switch it like the real backend does. */
export function stubAuth({ loggedInAs }: { loggedInAs: string | null }) {
  let current: CurrentUser = loggedInAs
    ? { isAuthenticated: true, userName: loggedInAs }
    : { isAuthenticated: false, userName: null }
  const requests = { logIn: [] as unknown[], logOut: 0 }

  server.use(
    http.get('/api/auth/me', () => HttpResponse.json(current)),
    http.post('/api/auth/login', async ({ request }) => {
      const body = (await request.json()) as { userName: string; password: string }
      requests.logIn.push(body)
      if (body.userName === 'admin' && body.password === 'correct horse battery staple') {
        current = { isAuthenticated: true, userName: 'admin' }
        return new HttpResponse(null, { status: 204 })
      }
      return HttpResponse.json(
        { title: 'Invalid user name or password.', status: 401 },
        { status: 401, headers: { 'Content-Type': 'application/problem+json' } },
      )
    }),
    http.post('/api/auth/logout', () => {
      requests.logOut++
      current = { isAuthenticated: false, userName: null }
      return new HttpResponse(null, { status: 204 })
    }),
    http.get('/api/admin/overview', () =>
      current.isAuthenticated
        ? HttpResponse.json({ userName: current.userName })
        : new HttpResponse(null, { status: 401 }),
    ),
    http.get('/api/status', () =>
      HttpResponse.json({
        applicationName: 'Statnice',
        database: { state: 'ready', pgvectorVersion: '0.8.7' },
      }),
    ),
  )
  return requests
}
