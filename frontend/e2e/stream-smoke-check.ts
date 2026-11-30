/**
 * Smoke check that an answer streams through the frontend's nginx (ADR-0005): it asks one question on
 * `POST /api/chat` and fails unless the answer arrives as several separate `delta` events, read at
 * different times, followed by `done`. A buffering proxy hands the whole answer over in one piece at the
 * end, which this check rejects.
 *
 * Run it against a running stack (`SMOKE_BASE_URL`, default http://localhost:8080):
 *   npm run smoke:stream
 * `deploy/smoke-check.sh` builds the Compose stack with a fake OpenRouter that streams slowly and runs
 * this check against it. Against a real deployment it asks one real question (one OpenRouter request),
 * solving a CAPTCHA challenge first like a visitor's browser.
 */
import { type Challenge, solveChallenge } from './captcha.ts'

const baseUrl = process.env.SMOKE_BASE_URL ?? 'http://localhost:8080'
const question = process.env.SMOKE_QUESTION ?? 'Co je normalizace databáze?'

/** An answer counts as streamed when its deltas came in this many separate reads… */
const minimumDeltaReads = 3
/** …spread over at least this long (a buffered answer arrives all at once). */
const minimumSpreadMs = 100

type Received = { type: string; at: number; read: number }

function fail(message: string): never {
  console.error(`FAIL: ${message}`)
  process.exit(1)
}

const challenge = await fetch(new URL('/api/captcha/challenge', baseUrl))
  .then((response) => {
    if (!response.ok) fail(`GET /api/captcha/challenge answered ${response.status}`)
    return response.json() as Promise<Challenge>
  })
  .catch((error: unknown) => fail(`cannot reach ${baseUrl}: ${String(error)}`))
const captcha = solveChallenge(challenge)

const start = performance.now()
const response = await fetch(new URL('/api/chat', baseUrl), {
  method: 'POST',
  headers: { 'Content-Type': 'application/json', Accept: 'text/event-stream' },
  body: JSON.stringify({ question, captcha }),
}).catch((error: unknown) => fail(`cannot reach ${baseUrl}: ${String(error)}`))

if (response.status !== 200) fail(`POST /api/chat answered ${response.status}`)
const contentType = response.headers.get('content-type') ?? ''
if (!contentType.startsWith('text/event-stream')) fail(`unexpected content type "${contentType}"`)

const received: Received[] = []
const decoder = new TextDecoder()
const reader = response.body!.getReader()
let pending = ''
for (let read = 0; ; read++) {
  const { done, value } = await reader.read()
  if (done) break
  const at = performance.now() - start
  pending += decoder.decode(value, { stream: true })
  const events = pending.split(/\r?\n\r?\n/)
  pending = events.pop() ?? ''
  for (const event of events) {
    const type = event.match(/^event: ?(.*)$/m)?.[1] ?? 'message'
    received.push({ type, at, read })
  }
}

for (const event of received) console.log(`${event.at.toFixed(0).padStart(6)} ms  ${event.type}`)

const deltas = received.filter((event) => event.type === 'delta')
const errorEvent = received.find((event) => event.type === 'error')
if (errorEvent)
  fail('the answer ended with an error event (is OpenRouter reachable and the key valid?)')
if (received.at(-1)?.type !== 'done') fail('the stream did not end with a done event')
const deltaReads = new Set(deltas.map((event) => event.read)).size
const spread = deltas.length > 0 ? deltas.at(-1)!.at - deltas[0].at : 0
if (deltaReads < minimumDeltaReads || spread < minimumSpreadMs) {
  fail(
    `${deltas.length} delta events arrived in ${deltaReads} reads over ${spread.toFixed(0)} ms; ` +
      `expected at least ${minimumDeltaReads} reads over ${minimumSpreadMs} ms, so the response looks buffered`,
  )
}
console.log(
  `OK: ${deltas.length} delta events streamed in ${deltaReads} separate reads over ${spread.toFixed(0)} ms`,
)
