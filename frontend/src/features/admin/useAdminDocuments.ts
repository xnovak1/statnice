import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type AdminDocument } from '../../api/client'
import { documentsKey } from '../documents/useDocuments'

const adminDocumentsKey = ['admin-documents'] as const

/** Every document with its processing details (`GET /api/admin/documents`). */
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
  })
}

/** Why the backend rejected an upload: its machine-readable `code` (see the API's problem responses). */
export type UploadRejection =
  | {
      code:
        'missingFile' | 'unsupportedFileType' | 'invalidPdf' | 'invalidWord' | 'conversionFailed'
    }
  | { code: 'fileTooLarge'; maxFileSizeBytes: number | null }

export class UploadRejectedError extends Error {
  readonly rejection: UploadRejection

  constructor(rejection: UploadRejection) {
    super(`Upload rejected: ${rejection.code}`)
    this.rejection = rejection
  }
}

const knownCodes = new Set([
  'missingFile',
  'unsupportedFileType',
  'invalidPdf',
  'invalidWord',
  'conversionFailed',
  'fileTooLarge',
])

/** Uploads a document; processing is synchronous, so it resolves with the ready or failed document. */
export function useUploadDocument() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (file: File): Promise<AdminDocument> => {
      const { data, error, response } = await api.POST('/api/admin/documents', {
        // The generated type describes the file as a string; send the real File as multipart form data.
        body: { file: file as unknown as string },
        bodySerializer: () => {
          const form = new FormData()
          form.append('file', file, file.name)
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
    },
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: adminDocumentsKey }),
        queryClient.invalidateQueries({ queryKey: documentsKey }),
      ]),
  })
}
