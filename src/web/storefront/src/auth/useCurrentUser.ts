import { type QueryClient, useQuery } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'
import { forgetCustomerData } from './customerData'

export type CurrentUser = components['schemas']['MeResponse']

const currentUserKey = ['auth', 'me'] as const

/** Stores who is signed in now (`null`: nobody) and drops what the previous customer had cached. */
export function changeCurrentUser(queryClient: QueryClient, user: CurrentUser | null) {
  queryClient.setQueryData(currentUserKey, user)
  forgetCustomerData(queryClient)
}

/**
 * Only customers have a cart and orders (Workflow.md §3). The admin app shares the cookie (ADR 0004), so staff can be
 * signed in here too. This decides what the page offers; the API is what refuses access.
 */
export function isCustomer(user: CurrentUser | null | undefined): user is CurrentUser {
  return user?.role === 'Customer'
}

/**
 * Who is signed in, read from the API on app start and again when the tab regains focus.
 * `null` means nobody is signed in. Nothing is stored in the browser: the HttpOnly cookie is the
 * only source of truth (ADR 0004).
 */
export function useCurrentUser() {
  return useQuery({
    queryKey: currentUserKey,
    queryFn: async ({ signal, client }): Promise<CurrentUser | null> => {
      const user = await readCurrentUser(signal)
      // Someone else signed in from another tab: what was cached until now may belong to either of them.
      const previous = client.getQueryData<CurrentUser | null>(currentUserKey)
      if (previous && previous.id !== user?.id) forgetCustomerData(client)
      return user
    },
  })
}

async function readCurrentUser(signal: AbortSignal): Promise<CurrentUser | null> {
  try {
    return await apiFetch<CurrentUser>('/api/auth/me', { signal })
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return null
    throw error
  }
}

/** The signed-in customer's id; `undefined` while loading, when nobody is signed in, and for staff. */
export function useCustomerId(): string | undefined {
  const { data: user } = useCurrentUser()
  return isCustomer(user) ? user.id : undefined
}
