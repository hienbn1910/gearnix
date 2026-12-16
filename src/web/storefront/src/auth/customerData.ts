import type { QueryClient } from '@tanstack/react-query'

const customerDataKey = 'customer-data'

/**
 * The start of the query key of everything that belongs to one customer (cart, orders). The customer's id is part of
 * the key, so the cache keeps two customers using the same browser apart.
 */
export function customerKey(customerId: string | undefined) {
  return [customerDataKey, customerId] as const
}

/** Drops every cached cart and order. */
export function forgetCustomerData(queryClient: QueryClient) {
  queryClient.removeQueries({ queryKey: [customerDataKey] })
}
