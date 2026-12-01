import { useQuery } from '@tanstack/react-query'
import { api, type DocumentDetails } from '../../api/client'
import { strings } from '../../strings'
import { documentsKey } from '../documents/useDocuments'

/** A document's details for the viewer (`GET /api/documents/{id}`); `null` when there is no such document. */
export function useDocument(id: string, enabled = true) {
  return useQuery({
    enabled,
    queryKey: [...documentsKey, 'detail', id],
    queryFn: async ({ signal }): Promise<DocumentDetails | null> => {
      const { data, response } = await api.GET('/api/documents/{id}', {
        params: { path: { id } },
        signal,
      })
      if (response.status === 404) return null
      if (!response.ok || data === undefined) {
        throw new Error(`GET /api/documents/${id} failed with ${response.status}`)
      }
      return data
    },
  })
}

/**
 * Why the viewer cannot show a document, or `null` when it can: it was deleted (`null`), processing has not stored
 * its file yet after the upload, or processing failed (its download is `documentNotReady` then). A document being
 * re-indexed is processing too, but keeps its file, so it is shown.
 */
export function unavailableMessage(document: DocumentDetails | null): string | null {
  if (document === null) return strings.viewer.deleted
  if (document.fileAvailable) return null
  return document.status === 'failed' ? strings.viewer.failed : strings.viewer.processing
}
