/**
 * A stand-in for OpenRouter's OpenAI-compatible API, so end-to-end tests ask questions without a key or
 * cost. Run it with `npm run fake:openrouter` and start the stack with `OpenRouter__BaseUrl` pointing at
 * it (see README). It is deterministic:
 *
 * - `POST /embeddings` returns 1536-dimensional bag-of-words vectors (each word hashed to a dimension),
 *   so passages that share words with a question are retrieved for it.
 * - `POST /chat/completions` streams an answer that cites the numbered source sharing the most words with
 *   the question, quoting its last line, or says that the documents do not contain the answer. With
 *   `FAKE_OPENROUTER_CHUNK_DELAY_MS` it pauses that long between pieces, like a real model, so a proxy
 *   that buffers the stream is caught (`deploy/smoke-check.sh`).
 * - The quiz's calls (told apart by their system message) are not streamed: a question prompt gets a fixed
 *   Czech question, an evaluation prompt a JSON evaluation, `partial` with feedback quoting source `[1]`.
 * - Like OpenRouter, both report what the call cost as `usage.cost` (the chat in a last chunk without
 *   choices): `FAKE_OPENROUTER_EMBEDDING_COST` and `FAKE_OPENROUTER_CHAT_COST` credits (US dollars), by
 *   default 0.00001 and 0.0001, so the daily cost cap (`CostCap__DailyLimit`) can be reached on purpose.
 */
import { createServer, type IncomingMessage, type ServerResponse } from 'node:http'
import { setTimeout as sleep } from 'node:timers/promises'

const dimensions = 1536
const port = Number(process.env.FAKE_OPENROUTER_PORT ?? 4010)
const chunkDelayMs = Number(process.env.FAKE_OPENROUTER_CHUNK_DELAY_MS ?? 0)
const embeddingCost = Number(process.env.FAKE_OPENROUTER_EMBEDDING_COST ?? 0.00001)
const chatCost = Number(process.env.FAKE_OPENROUTER_CHAT_COST ?? 0.0001)

const words = (text: string) => text.toLowerCase().match(/[\p{L}\p{N}]+/gu) ?? []

function hash(word: string) {
  let h = 2166136261
  for (const c of word) h = Math.imul(h ^ c.codePointAt(0)!, 16777619)
  return (h >>> 0) % dimensions
}

function embed(text: string): Float32Array {
  const vector = new Float32Array(dimensions)
  for (const word of words(text)) vector[hash(word)] += 1
  // A text without words still needs a non-zero vector for cosine distance.
  if (vector.every((v) => v === 0)) vector[0] = 1
  const norm = Math.hypot(...vector)
  return vector.map((v) => v / norm)
}

const unescape = (text: string) =>
  text
    .replaceAll('&lt;', '<')
    .replaceAll('&gt;', '>')
    .replaceAll('&quot;', '"')
    .replaceAll('&amp;', '&')

/**
 * The answer to the prompt `PromptBuilder` writes: sources in `<source>` tags, the earlier turns of the
 * conversation (each with a `<question>`), then the `<question>` asked now. It matches the sources against
 * the question asked now, or, when that shares no word with any, against every question of the conversation,
 * as a follow-up such as "and why?" is answered from what the conversation was about.
 */
function answer(prompt: string): string {
  const questions = [...prompt.matchAll(/<question>\n?([\s\S]*?)\n?<\/question>/g)].map((m) =>
    words(unescape(m[1])),
  )
  return (
    bestAnswer(prompt, new Set(questions.at(-1) ?? [])) ??
    bestAnswer(prompt, new Set(questions.flat())) ??
    'Nahrané dokumenty odpověď na tuto otázku neobsahují.'
  )
}

function bestAnswer(prompt: string, question: Set<string>): string | null {
  let best: { number: string; text: string; shared: number } | null = null
  for (const [, number, body] of prompt.matchAll(
    /<source number="\[(\d+)\]"[^>]*>\n([\s\S]*?)\n<\/source>/g,
  )) {
    const text = unescape(body)
    const shared = new Set(words(text).filter((w) => question.has(w))).size
    if (shared > 0 && (best === null || shared > best.shared)) best = { number, text, shared }
  }
  if (best === null) return null
  const quote = best.text
    .split('\n')
    .filter((line) => line.trim() !== '')
    .slice(-1)[0]
  return `Podle studijních materiálů: *${quote.trim()}* [${best.number}]`
}

async function readJson(request: IncomingMessage): Promise<Record<string, unknown>> {
  const chunks: Buffer[] = []
  for await (const chunk of request) chunks.push(chunk as Buffer)
  return JSON.parse(Buffer.concat(chunks).toString('utf8'))
}

function embeddings(body: Record<string, unknown>, response: ServerResponse) {
  const inputs = Array.isArray(body.input) ? (body.input as string[]) : [body.input as string]
  const base64 = body.encoding_format === 'base64'
  response.writeHead(200, { 'Content-Type': 'application/json' })
  response.end(
    JSON.stringify({
      object: 'list',
      model: body.model,
      data: inputs.map((input, index) => {
        const vector = embed(input)
        return {
          object: 'embedding',
          index,
          embedding: base64 ? Buffer.from(vector.buffer).toString('base64') : Array.from(vector),
        }
      }),
      usage: { prompt_tokens: inputs.length, total_tokens: inputs.length, cost: embeddingCost },
    }),
  )
}

/** The fixed question for the quiz's question prompt. */
const quizQuestion = 'Co říkají studijní materiály o tomto tématu?'

/**
 * The quiz's evaluation: always partly correct, quoting the last line of the first source with `[1]`, as the
 * JSON object the structured output asks for.
 */
function quizEvaluation(prompt: string): string {
  const first = /<source number="\[1\]"[^>]*>\n([\s\S]*?)\n<\/source>/.exec(prompt)
  const quote = unescape(first?.[1] ?? '')
    .split('\n')
    .filter((line) => line.trim() !== '')
    .slice(-1)[0]
  return JSON.stringify({
    verdict: 'partial',
    feedback: `Odpověď je jen částečně správná. Podle studijních materiálů: *${quote?.trim() ?? ''}* [1]`,
  })
}

/** The text of the last message with the role, whether its content is a string or a list of parts. */
function lastText(
  messages: { role: string; content: string | { text?: string }[] }[],
  role: string,
) {
  const last = messages.findLast((m) => m.role === role)
  return typeof last?.content === 'string'
    ? last.content
    : (last?.content ?? []).map((part) => part.text ?? '').join('')
}

async function chat(body: Record<string, unknown>, response: ServerResponse) {
  const messages = body.messages as { role: string; content: string | { text?: string }[] }[]
  const prompt = lastText(messages, 'user')
  const system = lastText(messages, 'system')
  if (system.includes('You are an examiner preparing')) {
    return complete(body, response, quizQuestion)
  }
  if (system.includes('You are an examiner evaluating')) {
    return complete(body, response, quizEvaluation(prompt))
  }
  const text = answer(prompt)
  const event = (fields: Record<string, unknown>) =>
    `data: ${JSON.stringify({
      id: 'fake',
      object: 'chat.completion.chunk',
      created: Math.floor(Date.now() / 1000),
      model: body.model,
      ...fields,
    })}\n\n`
  const chunk = (delta: Record<string, unknown>, finishReason: string | null) =>
    event({ choices: [{ index: 0, delta, finish_reason: finishReason }] })

  response.writeHead(200, { 'Content-Type': 'text/event-stream' })
  response.write(chunk({ role: 'assistant', content: '' }, null))
  for (const piece of text.match(/.{1,12}/gsu) ?? []) {
    if (chunkDelayMs > 0) await sleep(chunkDelayMs)
    response.write(chunk({ content: piece }, null))
  }
  response.write(chunk({}, 'stop'))
  response.write(
    event({
      choices: [],
      usage: { prompt_tokens: 1, completion_tokens: 1, total_tokens: 2, cost: chatCost },
    }),
  )
  response.end('data: [DONE]\n\n')
}

/** A response that is not streamed (the quiz's calls), reporting its cost in `usage` like OpenRouter. */
function complete(body: Record<string, unknown>, response: ServerResponse, text: string) {
  response.writeHead(200, { 'Content-Type': 'application/json' })
  response.end(
    JSON.stringify({
      id: 'fake',
      object: 'chat.completion',
      created: Math.floor(Date.now() / 1000),
      model: body.model,
      choices: [
        {
          index: 0,
          message: { role: 'assistant', content: text },
          finish_reason: 'stop',
        },
      ],
      usage: { prompt_tokens: 1, completion_tokens: 1, total_tokens: 2, cost: chatCost },
    }),
  )
}

createServer(async (request, response) => {
  try {
    const path = new URL(request.url ?? '/', 'http://localhost').pathname
    if (request.method === 'POST' && path.endsWith('/embeddings')) {
      return embeddings(await readJson(request), response)
    }
    if (request.method === 'POST' && path.endsWith('/chat/completions')) {
      return await chat(await readJson(request), response)
    }
    response.writeHead(404).end()
  } catch (error) {
    console.error(error)
    response.writeHead(500).end()
  }
}).listen(port, () => console.log(`Fake OpenRouter on http://localhost:${port}`))
