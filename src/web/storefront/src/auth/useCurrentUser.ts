import { useQuery } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'

export type CurrentUser = components['schemas']['MeResponse']

/** Query key of the current user; sign-in, register and sign-out update it. */
export const currentUserKey = ['auth', 'me'] as const

/**
 * Who is signed in, read from the API on app start and again when the tab regains focus.
 * `null` means nobody is signed in. Nothing is stored in the browser: the HttpOnly cookie is the
 * only source of truth (ADR 0004).
 */
export function useCurrentUser() {
  return useQuery({
    queryKey: currentUserKey,
    queryFn: async ({ signal }): Promise<CurrentUser | null> => {
      try {
        return await apiFetch<CurrentUser>('/api/auth/me', { signal })
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) return null
        throw error
      }
    },
  })
}
