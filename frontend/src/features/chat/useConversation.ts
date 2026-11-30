import { useCallback, useEffect, useRef, useState } from 'react'
import type { ConversationTurnRequest } from '../../api/client'
import { useCaptcha } from '../captcha/useCaptcha'
import { AnswerRequestError, streamAnswer } from './answerStream'
import {
  type Conversation,
  type Turn,
  clearConversations,
  loadConversations,
  saveConversation,
} from './conversationStorage'

/** The question being answered: `waiting` until the first piece of the answer arrives, then `streaming`. */
export type PendingTurn = {
  question: string
  status: 'waiting' | 'streaming'
  answer: string
  citations: Turn['citations']
}

/** The most earlier turns sent with a question; the backend accepts at most this many. */
export const maxHistoryTurns = 10

/** The longest earlier answer the backend accepts, in characters. */
const maxAnswerLength = 20000

const newConversation = (): Conversation => ({
  id: crypto.randomUUID(),
  topicId: null,
  turns: [],
})

/**
 * The chat's conversations (F1, F8). A question is asked with the earlier complete turns of the current
 * conversation, so follow-ups are answered in context; each finished turn is stored in this browser.
 * After a reload, the most recent conversation is current again. A visitor's questions carry a CAPTCHA
 * solution (L2), retried once with a new one when the server refuses it.
 */
export function useConversation() {
  const [conversations, setConversations] = useState(loadConversations)
  const [current, setCurrent] = useState<Conversation>(() => conversations[0] ?? newConversation())
  const [pending, setPending] = useState<PendingTurn | null>(null)
  const inFlight = useRef<AbortController | null>(null)
  const captcha = useCaptcha()

  const stop = useCallback(() => {
    inFlight.current?.abort()
    inFlight.current = null
    setPending(null)
  }, [])

  useEffect(() => () => inFlight.current?.abort(), [])

  const ask = useCallback(
    async (question: string, topicId: string | null) => {
      inFlight.current?.abort()
      const controller = new AbortController()
      inFlight.current = controller
      const base = current
      let turn: PendingTurn = { question, status: 'waiting', answer: '', citations: [] }
      let error: string | null = null
      let retryAt: number | null = null
      let finished = false
      const update = (change: Partial<PendingTurn>) => {
        turn = { ...turn, ...change }
        if (!controller.signal.aborted) setPending(turn)
      }
      setPending(turn)

      try {
        await captcha.send((solution) =>
          streamAnswer(
            { question, topicId, history: historyOf(base), captcha: solution },
            (event) => {
              switch (event.type) {
                case 'delta':
                  update({ status: 'streaming', answer: turn.answer + event.data.text })
                  break
                case 'citations':
                  update({ citations: event.data.citations })
                  break
                case 'done':
                  finished = true
                  break
                case 'error':
                  error = event.data.code
                  break
              }
            },
            controller.signal,
          ),
        )
        // A stream that ends without done or error was cut off.
        if (!finished && error === null) error = 'failed'
      } catch (reason) {
        error = reason instanceof AnswerRequestError ? reason.code : 'failed'
        retryAt = reason instanceof AnswerRequestError ? reason.retryAt : null
      }
      if (controller.signal.aborted) return

      inFlight.current = null
      const conversation: Conversation = {
        ...base,
        topicId,
        turns: [
          ...base.turns,
          {
            question,
            answer: turn.answer,
            citations: turn.citations,
            error,
            retryAt,
            answeredAt: Date.now(),
          },
        ],
      }
      setCurrent(conversation)
      setPending(null)
      setConversations(saveConversation(conversation))
    },
    [current, captcha],
  )

  const start = useCallback(() => {
    stop()
    setCurrent(newConversation())
  }, [stop])

  const open = useCallback(
    (id: string) => {
      const conversation = conversations.find((c) => c.id === id)
      if (!conversation) return
      stop()
      setCurrent(conversation)
    },
    [conversations, stop],
  )

  const clearHistory = useCallback(() => {
    stop()
    clearConversations()
    setConversations([])
    setCurrent(newConversation())
  }, [stop])

  return { conversations, current, pending, ask, start, open, clearHistory }
}

/** The latest complete turns, which give a follow-up its context; failed answers are left out. */
function historyOf(conversation: Conversation): ConversationTurnRequest[] {
  return conversation.turns
    .filter((turn) => turn.error === null)
    .slice(-maxHistoryTurns)
    .map((turn) => ({ question: turn.question, answer: turn.answer.slice(0, maxAnswerLength) }))
}
