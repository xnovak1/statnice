import { solveChallenge, solveChallengeWorkers } from 'altcha-lib/v1'
import AltchaWorker from 'altcha-lib/v1/worker?worker'
import type { Challenge } from '../../api/client'

/** More workers than this hardly help: the default challenge takes a fraction of a second on one core. */
const maxWorkers = 4

/**
 * Solves a challenge with the official ALTCHA solver (`altcha-lib`) in Web Workers, which split the range of
 * numbers between them, so the page stays responsive while the visitor types. Without Web Workers it solves on
 * the main thread, which awaits each hash. Not unit-tested: jsdom has no workers (see `src/test/setup.ts`).
 */
export async function solveInWorkers(challenge: Challenge): Promise<number> {
  const max = Number(challenge.maxnumber)
  const solution =
    typeof Worker === 'undefined'
      ? await solveChallenge(challenge.challenge, challenge.salt, challenge.algorithm, max).promise
      : await solveChallengeWorkers(
          () => new AltchaWorker(),
          Math.min(maxWorkers, Math.max(1, navigator.hardwareConcurrency || 1)),
          challenge.challenge,
          challenge.salt,
          challenge.algorithm,
          max,
        )
  if (solution === null) throw new Error('The challenge has no solution.')
  return solution.number
}
