import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'

export function useSystemStatus() {
  return useQuery({
    queryKey: ['system-status'],
    queryFn: async ({ signal }) => {
      const { data, response } = await api.GET('/api/status', { signal })
      if (!response.ok || data === undefined) {
        throw new Error(`GET /api/status failed with ${response.status}`)
      }
      return data
    },
  })
}
