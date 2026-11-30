import { http, HttpResponse } from 'msw'
import type { Challenge } from '../api/client'
import { server } from './server'

/** The challenge the `n`th request to `GET /api/captcha/challenge` gets (from 1): distinct, so tests can tell them apart. */
export const challengeNumber = (n: number): Challenge => ({
  algorithm: 'SHA-256',
  challenge: `challenge-${n}`,
  maxnumber: 1000,
  salt: `salt-${n}?expires=4102444800&`,
  signature: `signature-${n}`,
})

/** Stubs `GET /api/captcha/challenge` with a new challenge per request, and counts the requests. */
export function stubChallenges() {
  const requests = { count: 0 }
  server.use(
    http.get('/api/captcha/challenge', () => {
      requests.count++
      return HttpResponse.json(challengeNumber(requests.count))
    }),
  )
  return requests
}

/** The fields of a `captcha` solution as the browser sends it (base64 JSON), or `null` when none was sent. */
export function decodeSolution(captcha: string | null | undefined) {
  if (captcha === null || captcha === undefined) return null
  return JSON.parse(atob(captcha)) as {
    algorithm: string
    challenge: string
    number: number
    salt: string
    signature: string
  }
}
