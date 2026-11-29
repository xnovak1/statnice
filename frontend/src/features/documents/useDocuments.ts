import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api, type Document } from '../../api/client'

/** The prefix of every document list query; invalidating it refreshes the lists of all topics. */
export const documentsKey = ['documents'] as const

/**
 * The documents visitors can browse and download (`GET /api/documents`): all of them, or only those
 * of one exam topic.
 */
export function useDocuments(topicId: string | null = null) {
  return useQuery({
    queryKey: [...documentsKey, { topicId }],
    queryFn: async ({ signal }): Promise<Document[]> => {
      const { data, response } = await api.GET('/api/documents', {
        params: { query: topicId === null ? {} : { topicId } },
        signal,
      })
      if (!response.ok || data === undefined) {
        throw new Error(`GET /api/documents failed with ${response.status}`)
      }
      return data
    },
    // Keep showing the current list while another topic's loads, instead of a loading message.
    placeholderData: keepPreviousData,
  })
}
