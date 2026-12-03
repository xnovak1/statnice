import { waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { Challenge } from '../../api/client'
import { decodeSolution, stubChallenges } from '../../test/captchaHandlers'
import { createCaptcha } from './captcha'

/** Solves a stubbed challenge instantly: its number is the one in its name, times 10. */
const fakeSolver = async (challenge: Challenge) => Number(challenge.challenge.split('-')[1]) * 10

class Refused extends Error {
  readonly code: string
  constructor(code: string) {
    super(code)
    this.code = code
  }
}

describe('captcha', () => {
  it('prepares a solution in advance and sends it with the request', async () => {
    const challenges = stubChallenges()
    const captcha = createCaptcha(fakeSolver)

    captcha.prepare()
    await waitFor(() => expect(challenges.count).toBe(1))
    const sent: (string | undefined)[] = []
    const result = await captcha.send(async (solution) => {
      sent.push(solution)
      return 'answered'
    })

    expect(result).toBe('answered')
    expect(decodeSolution(sent[0])).toEqual({
      algorithm: 'SHA-256',
      challenge: 'challenge-1',
      number: 10,
      salt: 'salt-1?expires=4102444800&',
      signature: 'signature-1',
    })
  })

  it('prepares the next solution right after each request, so every request uses a fresh one', async () => {
    const challenges = stubChallenges()
    const captcha = createCaptcha(fakeSolver)
    const sent: string[] = []
    const request = async (solution?: string) => {
      sent.push(decodeSolution(solution)!.challenge)
    }

    await captcha.send(request)
    await waitFor(() => expect(challenges.count).toBe(2))
    await captcha.send(request)

    expect(sent).toEqual(['challenge-1', 'challenge-2'])
    await waitFor(() => expect(challenges.count).toBe(3))
  })

  it('retries once with a new solution when the server refuses one', async () => {
    stubChallenges()
    const captcha = createCaptcha(fakeSolver)
    const sent: string[] = []

    const result = await captcha.send(async (solution) => {
      sent.push(decodeSolution(solution)!.challenge)
      if (sent.length === 1) throw new Refused('captchaFailed')
      return 'answered'
    })

    expect(result).toBe('answered')
    expect(sent).toEqual(['challenge-1', 'challenge-2'])
  })

  it('gives up when the new solution is refused too', async () => {
    stubChallenges()
    const captcha = createCaptcha(fakeSolver)
    let attempts = 0

    await expect(
      captcha.send(async () => {
        attempts++
        throw new Refused('captchaFailed')
      }),
    ).rejects.toMatchObject({ code: 'captchaFailed' })
    expect(attempts).toBe(2)
  })

  it('does not retry other failures', async () => {
    stubChallenges()
    const captcha = createCaptcha(fakeSolver)
    let attempts = 0

    await expect(
      captcha.send(async () => {
        attempts++
        throw new Refused('rateLimited')
      }),
    ).rejects.toMatchObject({ code: 'rateLimited' })
    expect(attempts).toBe(1)
  })
})
