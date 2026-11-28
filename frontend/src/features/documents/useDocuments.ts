import { useQuery } from '@tanstack/react-query'
import { api, type Document } from '../../api/client'

export const documentsKey = ['documents'] as const

/** The documents visitors can browse and download (`GET /api/documents`). */
export function useDocuments() {
  return useQuery({
    queryKey: documentsKey,
    queryFn: async ({ signal }): Promise<Document[]> => {
      const { data, response } = await api.GET('/api/documents', { signal })
      if (!response.ok || data === undefined) {
        throw new Error(`GET /api/documents failed with ${response.status}`)
      }
      return data
    },
  })
}
