import { MutationCache, QueryCache, QueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { changeCurrentUser } from '../auth/customerData'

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
    queries: {
      // A 4xx answer will not change on retry; anything else (network, 5xx) is retried once.
      retry: (failureCount, error) =>
        !(error instanceof ApiError && error.status >= 400 && error.status < 500) && failureCount < 1,
    },
  },
})
