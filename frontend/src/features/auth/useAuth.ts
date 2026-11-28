import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router'
import { api, type CurrentUser, type LogInRequest } from '../../api/client'
import { paths } from '../../paths'

const currentUserKey = ['current-user'] as const

/** Who is using the app: a visitor or the logged-in admin (`GET /api/auth/me`). */
export function useCurrentUser() {
  return useQuery({
    queryKey: currentUserKey,
    queryFn: async ({ signal }): Promise<CurrentUser> => {
      const { data, response } = await api.GET('/api/auth/me', { signal })
      if (!response.ok || data === undefined) {
        throw new Error(`GET /api/auth/me failed with ${response.status}`)
      }
      return data
    },
  })
}

/** Thrown when the backend rejects the credentials (wrong name or password, or a locked-out account). */
export class LogInRejectedError extends Error {}

export function useLogIn() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (credentials: LogInRequest) => {
      const { response } = await api.POST('/api/auth/login', { body: credentials })
      if (response.status === 401) {
        throw new LogInRejectedError()
      }
      if (!response.ok) {
        throw new Error(`POST /api/auth/login failed with ${response.status}`)
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: currentUserKey }),
  })
}

/** Logs out and goes home; leaving first keeps admin routes from redirecting to the log-in page. */
export function useLogOut() {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  return useMutation({
    mutationFn: async () => {
      const { response } = await api.POST('/api/auth/logout')
      if (!response.ok) {
        throw new Error(`POST /api/auth/logout failed with ${response.status}`)
      }
    },
    // Drop everything cached while logged in (admin data), then re-ask who is using the app.
    onSuccess: async () => {
      // flushSync commits the move synchronously instead of in a transition that the refetch could overtake.
      await navigate(paths.home, { replace: true, flushSync: true })
      queryClient.removeQueries({ predicate: (query) => query.queryKey[0] !== currentUserKey[0] })
      await queryClient.invalidateQueries({ queryKey: currentUserKey })
    },
  })
}
