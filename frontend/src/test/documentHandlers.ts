import { http, HttpResponse, type JsonBodyType } from 'msw'
import type { AdminDocument, Topic } from '../api/client'
import { server } from './server'
import { algebra, graphs, logic } from './topicHandlers'

export const readyDocument: AdminDocument = {
  id: '0198c3a4-0000-7000-8000-000000000001',
  name: 'Lineární algebra.pdf',
  originalFormat: 'pdf',
  format: 'pdf',
  status: 'ready',
  uploadedAt: '2026-11-28T10:00:00+00:00',
  topics: [algebra],
  sizeBytes: 123456,
  failure: null,
  processedWith: {
    embeddingModel: 'openai/text-embedding-3-small',
    chunkLength: 512,
    chunkOverlap: 64,
  },
  outdated: false,
}

export const wordDocument: AdminDocument = {
  ...readyDocument,
  id: '0198c3a4-0000-7000-8000-000000000003',
  name: 'Grafy.docx',
  originalFormat: 'word',
  format: 'pdf',
  topics: [algebra, graphs],
}

export const htmlDocument: AdminDocument = {
  ...readyDocument,
  id: '0198c3a4-0000-7000-8000-000000000004',
  name: 'Grafy.html',
  originalFormat: 'html',
  format: 'html',
  topics: [graphs],
}

/** A sanitized HTML file as the backend stores it, with an anchor on each block of text. */
export const graphsHtml = `<!DOCTYPE html>
<html><head><meta charset="utf-8"><title>Grafy</title></head><body>
<h1 data-anchor="a1">Grafy</h1><p data-anchor="a2">Graf je množina vrcholů.</p>
<h2 data-anchor="a3">Stromy</h2><p data-anchor="a4">Strom je souvislý graf bez cyklů.</p>
</body></html>`

/** Stubs the stored file of a document (`GET /api/documents/:id/file`) with the given HTML. */
export function stubHtmlFile(html: string) {
  server.use(
    http.get('/api/documents/:id/file', () =>
      HttpResponse.text(html, { headers: { 'Content-Type': 'text/html; charset=utf-8' } }),
    ),
  )
}

export const failedDocument: AdminDocument = {
  id: '0198c3a4-0000-7000-8000-000000000002',
  name: 'Sken přednášky.pdf',
  originalFormat: 'pdf',
  format: 'pdf',
  status: 'failed',
  uploadedAt: '2026-11-28T11:00:00+00:00',
  topics: [],
  sizeBytes: 654321,
  failure: 'noExtractableText',
  processedWith: null,
  outdated: false,
}

/** Processed with a chunk length the configuration no longer has, so it needs re-indexing (ADR-0002). */
export const outdatedDocument: AdminDocument = {
  ...readyDocument,
  id: '0198c3a4-0000-7000-8000-000000000004',
  name: 'Statistika.pdf',
  topics: [],
  processedWith: { ...readyDocument.processedWith!, chunkLength: 256 },
  outdated: true,
}

/** The view of a document visitors get, without the admin's processing details. */
const toPublic = ({
  id,
  name,
  originalFormat,
  format,
  status,
  uploadedAt,
  topics,
}: AdminDocument) => ({
  id,
  name,
  originalFormat,
  format,
  status,
  uploadedAt,
  topics,
})

/**
 * Stubs the document list for visitors (`GET /api/documents`) with the public view of the documents,
 * filtered by `topicId` like the backend. Returns the topic ids it was asked for (null for all).
 */
export function stubDocuments(documents: AdminDocument[]) {
  const requestedTopics: (string | null)[] = []
  server.use(
    http.get('/api/documents', ({ request }) => {
      const topicId = new URL(request.url).searchParams.get('topicId')
      requestedTopics.push(topicId)
      return HttpResponse.json(
        documents
          .filter((d) => topicId === null || d.topics.some((t) => t.id === topicId))
          .map(toPublic),
      )
    }),
  )
  return requestedTopics
}

/** The API's answer for a document that does not exist, for example because the admin deleted it. */
export const documentNotFound = () =>
  HttpResponse.json(
    { status: 404, title: 'The document does not exist.', code: 'documentNotFound' },
    { status: 404, headers: { 'Content-Type': 'application/problem+json' } },
  )

/**
 * Stubs one document's details (`GET /api/documents/:id`): those in `documents`, 404 for the rest. Like the backend,
 * a document's file is available unless it failed, or is processing after an upload (`uploadedDocument`'s id);
 * a processing document with another id stands for one being re-indexed, which keeps its file.
 */
export function stubDocument(documents: AdminDocument[]) {
  server.use(
    http.get('/api/documents/:id', ({ params }) => {
      const document = documents.find((d) => d.id === params.id)
      if (document === undefined) return documentNotFound()
      const fileAvailable =
        document.status === 'ready' ||
        (document.status === 'processing' && document.id !== uploadedDocument.id)
      return HttpResponse.json({ ...toPublic(document), fileAvailable })
    }),
  )
}

type UploadResponse = { status: number; body: JsonBodyType }

/** An upload the backend has accepted (202) and is still processing in the background (L3). */
export const uploadedDocument: AdminDocument = {
  ...readyDocument,
  id: '0198c3a4-0000-7000-8000-0000000000ff',
  name: 'Grafy.pdf',
  status: 'processing',
  topics: [],
  processedWith: null,
}

/**
 * Stubs the admin document list, upload, topic changes, deletes and re-indexing. A successful upload (202) adds the
 * returned document to the list as processing, like the backend; `respondToUpload` decides what each upload returns (it is told the file's content and its
 * position among the uploads), by default the uploaded document with the topics it was sent. Topic ids are looked up in `topics`. `finishProcessing`
 * stands in for the background worker: it changes a listed document, e.g. to ready. `listRequests` counts how often
 * the list was fetched.
 *
 * The recorded uploads hold the file part's type and content but not its name: Node's `Request`
 * loses the name of a jsdom `File`. The end-to-end test checks the name in a real browser.
 */
export function stubAdminDocuments(
  documents: AdminDocument[],
  respondToUpload?: (upload: { content: string; index: number }) => UploadResponse,
  topics: Topic[] = [algebra, graphs, logic],
) {
  let current = [...documents]
  const uploads: { type: string; content: string; topicIds: string[] }[] = []
  const topicChanges: { documentId: string; topicIds: string[] }[] = []
  const deleted: string[] = []
  let reindexRequests = 0
  let listRequests = 0
  const topicsOf = (ids: string[]) =>
    topics.filter((t) => ids.includes(t.id)).sort((a, b) => a.name.localeCompare(b.name, 'cs'))
  server.use(
    http.get('/api/admin/documents', () => {
      listRequests++
      return HttpResponse.json(current)
    }),
    // Queues the outdated documents for re-indexing, like the backend: each is processing until
    // `finishProcessing` is called for it.
    http.post('/api/admin/documents/reindex', () => {
      reindexRequests++
      const queued = current.filter((d) => d.outdated).length
      current = current.map((d) =>
        d.outdated
          ? { ...d, status: 'processing' as const, outdated: false, processedWith: null }
          : d,
      )
      return HttpResponse.json({ queued }, { status: 202 })
    }),
    http.put('/api/admin/documents/:id/topics', async ({ request, params }) => {
      const { topicIds } = (await request.json()) as { topicIds: string[] }
      const documentId = params.id as string
      topicChanges.push({ documentId, topicIds })
      current = current.map((d) => (d.id === documentId ? { ...d, topics: topicsOf(topicIds) } : d))
      return HttpResponse.json(current.find((d) => d.id === documentId))
    }),
    http.delete('/api/admin/documents/:id', ({ params }) => {
      const documentId = params.id as string
      if (!current.some((d) => d.id === documentId)) {
        return documentNotFound()
      }
      deleted.push(documentId)
      current = current.filter((d) => d.id !== documentId)
      return new HttpResponse(null, { status: 204 })
    }),
    http.post('/api/admin/documents', async ({ request }) => {
      const form = await request.formData()
      const file = form.get('file') as File
      const topicIds = form.getAll('topicIds') as string[]
      const content = await file.text()
      uploads.push({ type: file.type, content, topicIds })
      const { status, body } = respondToUpload?.({ content, index: uploads.length - 1 }) ?? {
        status: 202,
        body: { ...uploadedDocument, topics: topicsOf(topicIds) },
      }
      if (status === 202) {
        current = [body as AdminDocument, ...current]
        return HttpResponse.json(body, { status })
      }
      return HttpResponse.json(body, {
        status,
        headers: { 'Content-Type': 'application/problem+json' },
      })
    }),
  )
  return {
    uploads,
    topicChanges,
    deleted,
    reindexRequests: () => reindexRequests,
    listRequests: () => listRequests,
    finishProcessing: (documentId: string, changes: Partial<AdminDocument>) => {
      current = current.map((d) => (d.id === documentId ? { ...d, ...changes } : d))
    },
  }
}
