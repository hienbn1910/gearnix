import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'
import { type CurrentUser, currentUserKey } from './useCurrentUser'

type LoginRequest = components['schemas']['LoginRequest']

/** Signs in; the API sets the auth cookie and answers with the user. */
export function useSignIn() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (request: LoginRequest) => apiFetch<CurrentUser>('/api/auth/login', { method: 'POST', body: request }),
    onSuccess: (user) => queryClient.setQueryData(currentUserKey, user),
  })
}

/**
 * Signs out. A 401 means the session had already ended, which is the same outcome.
 * Cached admin data is dropped, so nothing from this session is shown to the next user.
 */
export function useSignOut() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async () => {
      try {
        await apiFetch<void>('/api/auth/logout', { method: 'POST' })
      } catch (error) {
        if (!(error instanceof ApiError && error.status === 401)) throw error
      }
    },
    onSuccess: () => {
      queryClient.removeQueries({ queryKey: ['admin'] })
      queryClient.setQueryData(currentUserKey, null)
    },
  })
}
