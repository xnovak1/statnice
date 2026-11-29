import { strings } from '../../strings'

const time = new Intl.DateTimeFormat('cs-CZ', { hour: 'numeric', minute: '2-digit' })
const date = new Intl.DateTimeFormat('cs-CZ', { day: 'numeric', month: 'numeric' })

const minute = 60_000

/**
 * When a limit lets the visitor ask again, in Czech: `v 14:35`, or `30. 11. v 0:40` on another day.
 * The time is rounded up to the minute, so asking at the time shown works.
 */
export function askAgainAt(retryAt: number, now = Date.now()): string {
  const at = new Date(Math.ceil(retryAt / minute) * minute)
  const today = new Date(now).toDateString() === at.toDateString()
  return strings.chat.askAgainAt(time.format(at), today ? null : date.format(at))
}
