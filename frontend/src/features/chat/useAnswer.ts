import { useCallback, useRef, useState } from 'react'
import type { Citation } from '../../api/client'
import { AnswerRequestError, streamAnswer } from './answerStream'

export type AnswerState = {
  question: string | null
  /** `waiting` until the first piece of the answer arrives, then `streaming` until it is done. */
  status: 'idle' | 'waiting' | 'streaming' | 'done' | 'failed'
  text: string
  citations: Citation[]
  /** The machine-readable reason the answer failed, e.g. `providerError`. */
  error: string | null
}

const idle: AnswerState = { question: null, status: 'idle', text: '', citations: [], error: null }

/**
 * One question and its streamed answer, from the documents of a topic (`null`: all of them); asking again
 * starts over (one question per conversation for now).
 */
export function useAnswer() {
  const [state, setState] = useState<AnswerState>(idle)
  const current = useRef<AbortController | null>(null)

  const ask = useCallback(async (question: string, topicId: string | null) => {
    current.current?.abort()
    const controller = new AbortController()
    current.current = controller
    setState({ ...idle, question, status: 'waiting' })
    const update = (change: (state: AnswerState) => AnswerState) => {
      if (!controller.signal.aborted) setState(change)
    }

    try {
      await streamAnswer(
        { question, topicId },
        (event) => {
          switch (event.type) {
            case 'delta':
              update((s) => ({ ...s, status: 'streaming', text: s.text + event.data.text }))
              break
            case 'citations':
              update((s) => ({ ...s, citations: event.data.citations }))
              break
            case 'done':
              update((s) => ({ ...s, status: 'done' }))
              break
            case 'error':
              update((s) => ({ ...s, status: 'failed', error: event.data.code }))
              break
          }
        },
        controller.signal,
      )
      // A stream that ends without done or error was cut off.
      update((s) => (s.status === 'done' || s.status === 'failed' ? s : failed(s, 'failed')))
    } catch (error) {
      if (controller.signal.aborted) return
      update((s) => failed(s, error instanceof AnswerRequestError ? error.code : 'failed'))
    }
  }, [])

  return { ...state, ask }
}

const failed = (state: AnswerState, error: string): AnswerState => ({
  ...state,
  status: 'failed',
  error,
})
