import { type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type AdminDocument } from '../../api/client'
import { documentsKey } from '../documents/useDocuments'

export const adminDocumentsKey = ['admin-documents'] as const

/** How often the list is refetched while a document is processing in the background (L3). */
export const processingRefetchMs = 2000

/**
 * Every document with its processing details (`GET /api/admin/documents`). While any document is processing, the
 * list refetches itself every {@link processingRefetchMs} ms, so the admin sees it become ready or failed.
 */
export function useAdminDocuments() {
  return useQuery({
    queryKey: adminDocumentsKey,
    queryFn: async ({ signal }): Promise<AdminDocument[]> => {
      const { data, response } = await api.GET('/api/admin/documents', { signal })
      if (!response.ok || data === undefined) {
        throw new Error(`GET /api/admin/documents failed with ${response.status}`)
      }
      return data
    },
    refetchInterval: (query) =>
      query.state.data?.some((d) => d.status === 'processing') ? processingRefetchMs : false,
  })
}

/** Refetches both the admin's and the public document lists after a document changed. */
function invalidateDocumentLists(queryClient: QueryClient) {
  return Promise.all([
    queryClient.invalidateQueries({ queryKey: adminDocumentsKey }),
    queryClient.invalidateQueries({ queryKey: documentsKey }),
  ])
}

/** Why the backend rejected an upload: its machine-readable `code` (see the API's problem responses). */
export type UploadRejection =
  | { code: 'missingFile' | 'unsupportedFileType' | 'unknownTopic' }
  | { code: 'fileTooLarge'; maxFileSizeBytes: number | null }

export class UploadRejectedError extends Error {
  readonly rejection: UploadRejection

  constructor(rejection: UploadRejection) {
    super(`Upload rejected: ${rejection.code}`)
    this.rejection = rejection
  }
}

const knownCodes = new Set(['missingFile', 'unsupportedFileType', 'fileTooLarge', 'unknownTopic'])

/**
 * Uploads a document with the exam topics to assign it. The backend only checks the file's size and type and the
 * topics, then accepts it (202) and processes it in the background (L3): it resolves with the document as
 * processing, and an unreadable file ends failed later, with the reason in the list.
 */
async function uploadDocument(file: File, topicIds: string[]): Promise<AdminDocument> {
  const { data, error, response } = await api.POST('/api/admin/documents', {
    // The generated type describes the file as a string; send the real File as multipart form data.
    body: { file: file as unknown as string, topicIds },
    bodySerializer: () => {
      const form = new FormData()
      form.append('file', file, file.name)
      // One field per topic, as the API expects.
      for (const topicId of topicIds) {
        form.append('topicIds', topicId)
      }
      return form
    },
  })
  if (data !== undefined) {
    return data
  }
  const problem = (error ?? {}) as { code?: unknown; maxFileSizeBytes?: unknown }
  // A request far over the limit is cut off before the API can say more than 413.
  if (response.status === 413) {
    const max = typeof problem.maxFileSizeBytes === 'number' ? problem.maxFileSizeBytes : null
    throw new UploadRejectedError({ code: 'fileTooLarge', maxFileSizeBytes: max })
  }
  if (typeof problem.code === 'string' && knownCodes.has(problem.code)) {
    throw new UploadRejectedError({ code: problem.code } as UploadRejection)
  }
  throw new Error(`POST /api/admin/documents failed with ${response.status}`)
}

/** What became of one file of an upload: the accepted document, or why it was not. */
export type UploadOutcome =
  | { file: string; document: AdminDocument; error: null }
  | { file: string; document: null; error: unknown }

/**
 * Uploads several files with the same exam topics, one request per file and one after another, in the order given.
 * A file the backend rejects (or whose request fails) does not stop the others: the result lists what became of
 * each file. The document lists are refreshed as each file is accepted.
 */
export function useUploadDocuments() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async ({
      files,
      topicIds,
    }: {
      files: File[]
      topicIds: string[]
    }): Promise<UploadOutcome[]> => {
      const outcomes: UploadOutcome[] = []
      for (const file of files) {
        try {
          const document = await uploadDocument(file, topicIds)
          outcomes.push({ file: file.name, document, error: null })
          void invalidateDocumentLists(queryClient)
        } catch (error) {
          outcomes.push({ file: file.name, document: null, error })
        }
      }
      return outcomes
    },
    onSettled: () => invalidateDocumentLists(queryClient),
  })
}

/** Why the backend refused new topics for a document. */
export class DocumentTopicsRejectedError extends Error {
  readonly code: 'unknownTopic' | 'notFound'

  constructor(code: 'unknownTopic' | 'notFound') {
    super(`Changing the topics was rejected: ${code}`)
    this.code = code
  }
}

/** Replaces the exam topics of a document (`PUT /api/admin/documents/{id}/topics`). */
export function useSetDocumentTopics() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async ({
      documentId,
      topicIds,
    }: {
      documentId: string
      topicIds: string[]
    }): Promise<AdminDocument> => {
      const { data, error, response } = await api.PUT('/api/admin/documents/{id}/topics', {
        params: { path: { id: documentId } },
        body: { topicIds },
      })
      if (data !== undefined) {
        return data
      }
      if (response.status === 404) {
        throw new DocumentTopicsRejectedError('notFound')
      }
      if ((error as { code?: unknown } | undefined)?.code === 'unknownTopic') {
        throw new DocumentTopicsRejectedError('unknownTopic')
      }
      throw new Error(
        `PUT /api/admin/documents/${documentId}/topics failed with ${response.status}`,
      )
    },
    onSuccess: () => invalidateDocumentLists(queryClient),
  })
}

/**
 * Deletes a document with its file and chunks (`DELETE /api/admin/documents/{id}`). One that is
 * already gone counts as deleted: either way it is no longer in the list.
 */
export function useDeleteDocument() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (document: AdminDocument): Promise<AdminDocument> => {
      const { response } = await api.DELETE('/api/admin/documents/{id}', {
        params: { path: { id: document.id } },
      })
      if (!response.ok && response.status !== 404) {
        throw new Error(`DELETE /api/admin/documents/${document.id} failed with ${response.status}`)
      }
      return document
    },
    onSuccess: () => invalidateDocumentLists(queryClient),
  })
}

/** How many outdated documents were queued for re-indexing. */
export type ReindexResult = { queued: number }

/**
 * Queues the outdated documents for re-indexing (`POST /api/admin/documents/reindex`): each becomes `processing`
 * until the backend has rebuilt its chunks with the current settings, so the list refreshes itself meanwhile.
 * Resolves with how many were queued.
 */
export function useReindexDocuments() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (): Promise<ReindexResult> => {
      const { data, response } = await api.POST('/api/admin/documents/reindex')
      if (data === undefined) {
        throw new Error(`POST /api/admin/documents/reindex failed with ${response.status}`)
      }
      // The OpenAPI document allows integers as strings too; the API sends numbers.
      return { queued: Number(data.queued) }
    },
    onSuccess: () => invalidateDocumentLists(queryClient),
  })
}
