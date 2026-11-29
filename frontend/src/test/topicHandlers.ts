import { http, HttpResponse } from 'msw'
import type { Topic } from '../api/client'
import { server } from './server'

export const algebra: Topic = { id: '0198c3a4-0000-7000-8000-0000000000a1', name: 'Algebra' }
export const graphs: Topic = { id: '0198c3a4-0000-7000-8000-0000000000a2', name: 'Grafy' }
export const logic: Topic = { id: '0198c3a4-0000-7000-8000-0000000000a3', name: 'Logika' }

const problem = (status: number, code: string) =>
  HttpResponse.json(
    { status, code },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  )

/**
 * Stubs the public topic list and the admin's create, rename and delete, keeping the list like the
 * backend: ordered by name, names unique ignoring case. Returns the recorded requests.
 */
export function stubTopics(topics: Topic[]) {
  let current = [...topics]
  const requests = { created: [] as string[], renamed: [] as Topic[], deleted: [] as string[] }
  const sorted = () => [...current].sort((a, b) => a.name.localeCompare(b.name, 'cs'))
  const taken = (name: string, exceptId?: string) =>
    current.some((t) => t.id !== exceptId && t.name.toLowerCase() === name.toLowerCase())

  server.use(
    http.get('/api/topics', () => HttpResponse.json(sorted())),
    http.post('/api/admin/topics', async ({ request }) => {
      const name = ((await request.json()) as { name: string }).name.trim()
      requests.created.push(name)
      if (name === '') return problem(400, 'emptyName')
      if (taken(name)) return problem(409, 'duplicateName')
      const topic = {
        id: `0198c3a4-0000-7000-8000-${String(current.length + 1).padStart(12, '0')}`,
        name,
      }
      current = [...current, topic]
      return HttpResponse.json(topic, { status: 201 })
    }),
    http.put('/api/admin/topics/:id', async ({ request, params }) => {
      const name = ((await request.json()) as { name: string }).name.trim()
      const id = params.id as string
      requests.renamed.push({ id, name })
      if (name === '') return problem(400, 'emptyName')
      if (taken(name, id)) return problem(409, 'duplicateName')
      current = current.map((t) => (t.id === id ? { id, name } : t))
      return HttpResponse.json({ id, name })
    }),
    http.delete('/api/admin/topics/:id', ({ params }) => {
      requests.deleted.push(params.id as string)
      current = current.filter((t) => t.id !== params.id)
      return new HttpResponse(null, { status: 204 })
    }),
  )
  return requests
}
