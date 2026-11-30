import { useQuery } from '@tanstack/react-query'
import { api, type Document } from '../../api/client'
import { documentsKey } from '../documents/useDocuments'

/** A document's details for the viewer (`GET /api/documents/{id}`); `null` when there is no such document. */
export function useDocument(id: string, enabled = true) {
  return useQuery({
    enabled,
    queryKey: [...documentsKey, 'detail', id],
    queryFn: async ({ signal }): Promise<Document | null> => {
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
