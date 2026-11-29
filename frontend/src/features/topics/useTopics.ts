import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type Topic } from '../../api/client'
import { adminDocumentsKey } from '../admin/useAdminDocuments'
import { documentsKey } from '../documents/useDocuments'

export const topicsKey = ['topics'] as const

/** The exam topics, ordered by name (`GET /api/topics`); public, for the filters and the admin. */
export function useTopics() {
  return useQuery({
    queryKey: topicsKey,
    queryFn: async ({ signal }): Promise<Topic[]> => {
      const { data, response } = await api.GET('/api/topics', { signal })
      if (!response.ok || data === undefined) {
        throw new Error(`GET /api/topics failed with ${response.status}`)
      }
      return data
    },
  })
}

/** Why the backend rejected a topic name: its machine-readable `code`. */
export type TopicRejection =
  | { code: 'emptyName' | 'duplicateName' | 'notFound' }
  | { code: 'nameTooLong'; maxNameLength: number | null }

export class TopicRejectedError extends Error {
  readonly rejection: TopicRejection

  constructor(rejection: TopicRejection) {
    super(`Topic rejected: ${rejection.code}`)
    this.rejection = rejection
  }
}

function rejection(error: unknown, response: Response): TopicRejectedError | Error {
  const problem = (error ?? {}) as { code?: unknown; maxNameLength?: unknown }
  if (response.status === 404) {
    return new TopicRejectedError({ code: 'notFound' })
  }
  if (problem.code === 'nameTooLong') {
    const max = typeof problem.maxNameLength === 'number' ? problem.maxNameLength : null
    return new TopicRejectedError({ code: 'nameTooLong', maxNameLength: max })
  }
  if (problem.code === 'emptyName' || problem.code === 'duplicateName') {
    return new TopicRejectedError({ code: problem.code })
  }
  return new Error(`Saving the topic failed with ${response.status}`)
}

/**
 * Refreshes everything that shows topics after one changed: the topic list and the document lists
 * (documents show their topics' names, and a deleted topic disappears from them).
 */
function useInvalidateTopics() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: topicsKey }),
      queryClient.invalidateQueries({ queryKey: documentsKey }),
      queryClient.invalidateQueries({ queryKey: adminDocumentsKey }),
    ])
}

export function useCreateTopic() {
  const invalidate = useInvalidateTopics()
  return useMutation({
    mutationFn: async (name: string): Promise<Topic> => {
      const { data, error, response } = await api.POST('/api/admin/topics', { body: { name } })
      if (data !== undefined) {
        return data
      }
      throw rejection(error, response)
    },
    onSuccess: invalidate,
  })
}

export function useRenameTopic() {
  const invalidate = useInvalidateTopics()
  return useMutation({
    mutationFn: async ({ id, name }: Topic): Promise<Topic> => {
      const { data, error, response } = await api.PUT('/api/admin/topics/{id}', {
        params: { path: { id } },
        body: { name },
      })
      if (data !== undefined) {
        return data
      }
      throw rejection(error, response)
    },
    onSuccess: invalidate,
  })
}

export function useDeleteTopic() {
  const invalidate = useInvalidateTopics()
  return useMutation({
    mutationFn: async (id: string): Promise<void> => {
      const { response } = await api.DELETE('/api/admin/topics/{id}', { params: { path: { id } } })
      // Already deleted (404) is what the admin wanted, too.
      if (!response.ok && response.status !== 404) {
        throw new Error(`DELETE /api/admin/topics/${id} failed with ${response.status}`)
      }
    },
    onSuccess: invalidate,
  })
}
