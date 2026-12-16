import type { QueryClient } from '@tanstack/react-query'
import { type CurrentUser, currentUserKey } from './useCurrentUser'

const customerDataKey = 'customer-data'

/**
 * The start of the query key of everything that belongs to one customer (cart, orders). The customer's id is part of
 * the key, so one customer's data can never be shown to another one using the same browser.
 */
export function customerKey(customerId: string | undefined) {
  return [customerDataKey, customerId] as const
}

/** Stores who is signed in now (`null`: nobody) and drops every cached cart and order. */
export function changeCurrentUser(queryClient: QueryClient, user: CurrentUser | null) {
  queryClient.setQueryData(currentUserKey, user)
  queryClient.removeQueries({ queryKey: [customerDataKey] })
}
