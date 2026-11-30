import { createHash } from 'node:crypto'

/** A challenge from `GET /api/captcha/challenge` (ALTCHA, L2). */
export type Challenge = {
  algorithm: string
  challenge: string
  maxnumber: number | string
  salt: string
  signature: string
}

/**
 * Solves a challenge by brute force, as the browser does, and returns the `captcha` field for a request that
 * calls the API directly (the chat page solves its own). Runs in Node, without dependencies, so the smoke check
 * can use it too.
 */
export function solveChallenge(challenge: Challenge): string {
  for (let number = 0; number <= Number(challenge.maxnumber); number++) {
    const hash = createHash('sha256')
      .update(challenge.salt + number)
      .digest('hex')
    if (hash === challenge.challenge) {
      const { algorithm, salt, signature } = challenge
      return btoa(
        JSON.stringify({ algorithm, challenge: challenge.challenge, number, salt, signature }),
      )
    }
  }
  throw new Error('The challenge has no solution up to its maximum number.')
}
