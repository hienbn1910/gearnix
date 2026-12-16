import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'
import { changeCurrentUser } from './customerData'
import type { CurrentUser } from './useCurrentUser'

type LoginRequest = components['schemas']['LoginRequest']
type RegisterRequest = components['schemas']['RegisterRequest']

/** Signs in; the API sets the auth cookie and answers with the user. */
export function useSignIn() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (request: LoginRequest) => apiFetch<CurrentUser>('/api/auth/login', { method: 'POST', body: request }),
    onSuccess: (user) => changeCurrentUser(queryClient, user),
  })
}

/** Registers a customer, who is signed in at once (the API sets the auth cookie). */
export function useRegister() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (request: RegisterRequest) =>
      apiFetch<CurrentUser>('/api/auth/register', { method: 'POST', body: request }),
    onSuccess: (user) => changeCurrentUser(queryClient, user),
  })
}

/** Signs out. A 401 means the session had already ended, which is the same outcome. */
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
    onSuccess: () => changeCurrentUser(queryClient, null),
  })
}
