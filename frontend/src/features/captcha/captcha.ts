import type { Challenge } from '../../api/client'
import { solveInWorkers } from './solveInWorkers'

/** The `code` of the problem a request gets when its CAPTCHA solution is missing, invalid, expired or used. */
export const captchaFailed = 'captchaFailed'

/** Finds the secret number of a challenge (by brute force, off the main thread in the app). */
export type Solver = (challenge: Challenge) => Promise<number>

/**
 * The CAPTCHA (L2, ADR-0008): requests a bot could abuse carry the solution of a proof-of-work challenge (ALTCHA)
 * that the backend issued. A solution is prepared in advance, so it is normally ready when the visitor sends, and
 * the next one is prepared right after each request, since each is accepted only once.
 */
export type Captcha = {
  /** Starts fetching and solving a challenge now, unless a solution is already ready or on its way. */
  prepare(): void
  /**
   * Calls `request` with a solution (the base64 `captcha` field). When it fails with code `captchaFailed`
   * (e.g. the solution expired while the visitor was typing), it is called once more with a new solution;
   * a second refusal is passed on.
   */
  send<T>(request: (captcha: string) => Promise<T>): Promise<T>
}

export function createCaptcha(solve: Solver = solveInWorkers): Captcha {
  let prepared: Promise<string> | null = null

  const prepare = () => {
    if (prepared !== null) return
    const solution = fetchAndSolve(solve)
    // A failed one is not kept: the next request fetches another.
    solution.catch(() => {
      if (prepared === solution) prepared = null
    })
    prepared = solution
  }

  const take = (): Promise<string> => {
    prepare()
    const solution = prepared!
    prepared = null
    prepare()
    return solution
  }

  return {
    prepare,
    async send(request) {
      try {
        return await request(await take())
      } catch (error) {
        if (!isCaptchaFailure(error)) throw error
        return await request(await take())
      }
    },
  }
}

async function fetchAndSolve(solve: Solver): Promise<string> {
  const response = await globalThis.fetch('/api/captcha/challenge', { cache: 'no-store' })
  if (!response.ok) throw new Error(`GET /api/captcha/challenge failed with ${response.status}`)
  const challenge = (await response.json()) as Challenge
  const number = await solve(challenge)
  const { algorithm, challenge: hash, salt, signature } = challenge
  return btoa(JSON.stringify({ algorithm, challenge: hash, number, salt, signature }))
}

function isCaptchaFailure(error: unknown): boolean {
  return (
    typeof error === 'object' &&
    error !== null &&
    (error as { code?: unknown }).code === captchaFailed
  )
}
