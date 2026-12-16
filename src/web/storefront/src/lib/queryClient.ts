import { MutationCache, QueryCache, QueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { changeCurrentUser } from '../auth/useCurrentUser'

/**
 * The session ended on the server (it expired, or the account signed out elsewhere): the app follows, so pages that
 * need a customer go to sign-in. A wrong password is also a 401, but with the code `invalid_credentials`.
 */
function followEndedSession(error: Error) {
  if (error instanceof ApiError && error.code === 'unauthorized') changeCurrentUser(queryClient, null)
}

export const queryClient: QueryClient = new QueryClient({
  queryCache: new QueryCache({ onError: followEndedSession }),
  mutationCache: new MutationCache({ onError: followEndedSession }),
  defaultOptions: {
    // By default TanStack Query holds requests back while the browser is offline and sends them once it is online
    // again, even after the customer has left the page. An order must never be placed that way, so every request is
    // sent at once and fails as `network_error`.
    mutations: { networkMode: 'always' },
    queries: {
      networkMode: 'always',
      refetchOnReconnect: true, // off by default in this mode
      // A 4xx answer will not change on retry; anything else (network, 5xx) is retried once.
      retry: (failureCount, error) =>
        !(error instanceof ApiError && error.status >= 400 && error.status < 500) && failureCount < 1,
    },
  },
})
