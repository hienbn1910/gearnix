import { type QueryClient, useMutation, useQueryClient } from '@tanstack/react-query'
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

/** Ends the session on the server. A 401 means it had already ended, which is the same outcome. */
export async function signOutRequest(): Promise<void> {
  try {
    await apiFetch<void>('/api/auth/logout', { method: 'POST' })
  } catch (error) {
    if (!(error instanceof ApiError && error.status === 401)) throw error
  }
}

/**
 * Forgets the session in the browser: the user becomes "signed out" and cached admin data is dropped,
 * so nothing from this session is shown to whoever signs in next. Used by sign-out and by any 401.
 */
export function clearSession(queryClient: QueryClient) {
  queryClient.removeQueries({ queryKey: ['admin'] })
  queryClient.setQueryData(currentUserKey, null)
}

export function useSignOut() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: signOutRequest,
    onSuccess: () => clearSession(queryClient),
  })
}
