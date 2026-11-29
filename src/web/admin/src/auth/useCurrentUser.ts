import { useQuery } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'

export type CurrentUser = components['schemas']['MeResponse']

/** Query key of the current user; sign-in, sign-out and any 401 update it. */
export const currentUserKey = ['auth', 'me'] as const

/**
 * Who is signed in, read from the API on app start and again when the tab regains focus, so a sign-out in
 * another tab is noticed (both apps share one session, ADR 0009). `null` means nobody is signed in.
 * Nothing is stored in the browser: the HttpOnly cookie is the only source of truth (ADR 0004).
 * Role checks in the app only choose what to show; the API enforces access.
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
