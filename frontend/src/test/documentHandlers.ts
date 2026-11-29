import { http, HttpResponse, type JsonBodyType } from 'msw'
import type { AdminDocument } from '../api/client'
import { server } from './server'

export const readyDocument: AdminDocument = {
  id: '0198c3a4-0000-7000-8000-000000000001',
  name: 'Lineární algebra.pdf',
  originalFormat: 'pdf',
  format: 'pdf',
  status: 'ready',
  uploadedAt: '2026-11-28T10:00:00+00:00',
  sizeBytes: 123456,
  failure: null,
  processedWith: {
    embeddingModel: 'openai/text-embedding-3-small',
    chunkLength: 512,
    chunkOverlap: 64,
  },
}

export const wordDocument: AdminDocument = {
  ...readyDocument,
  id: '0198c3a4-0000-7000-8000-000000000003',
  name: 'Grafy.docx',
  originalFormat: 'word',
  format: 'pdf',
}

export const failedDocument: AdminDocument = {
  id: '0198c3a4-0000-7000-8000-000000000002',
  name: 'Sken přednášky.pdf',
  originalFormat: 'pdf',
  format: 'pdf',
  status: 'failed',
  uploadedAt: '2026-11-28T11:00:00+00:00',
  sizeBytes: 654321,
  failure: 'noExtractableText',
  processedWith: null,
}

/** Stubs the document list for visitors (`GET /api/documents`) with the public view of the documents. */
export function stubDocuments(documents: AdminDocument[]) {
  server.use(
    http.get('/api/documents', () =>
      HttpResponse.json(
        documents.map(({ id, name, originalFormat, format, status, uploadedAt }) => ({
          id,
          name,
          originalFormat,
          format,
          status,
          uploadedAt,
        })),
      ),
    ),
  )
}

type UploadResponse = { status: number; body: JsonBodyType }

export const uploadedDocument: AdminDocument = {
  ...readyDocument,
  id: '0198c3a4-0000-7000-8000-0000000000ff',
  name: 'Grafy.pdf',
}

/**
 * Stubs the admin document list and upload. A successful upload adds the returned document to the
 * list, like the backend; `respondToUpload` decides what the upload returns.
 *
 * The recorded uploads hold the file part's type and content but not its name: Node's `Request`
 * loses the name of a jsdom `File`. The end-to-end test checks the name in a real browser.
 */
export function stubAdminDocuments(
  documents: AdminDocument[],
  respondToUpload: () => UploadResponse = () => ({ status: 201, body: uploadedDocument }),
) {
  let current = [...documents]
  const uploads: { type: string; content: string }[] = []
  server.use(
    http.get('/api/admin/documents', () => HttpResponse.json(current)),
    http.post('/api/admin/documents', async ({ request }) => {
      const file = (await request.formData()).get('file') as File
      uploads.push({ type: file.type, content: await file.text() })
      const { status, body } = respondToUpload()
      if (status === 201) {
        current = [body as AdminDocument, ...current]
        return HttpResponse.json(body, { status })
      }
      return HttpResponse.json(body, {
        status,
        headers: { 'Content-Type': 'application/problem+json' },
      })
    }),
  )
  return uploads
}
