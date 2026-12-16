import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'
import { customerKey } from '../auth/customerData'
import { useCustomerId } from '../auth/useCurrentUser'
import { pageSize } from '../lib/paging'

type OrderPage = components['schemas']['PagedResponseOfOrderSummaryResponse']
export type OrderDetail = components['schemas']['OrderDetailResponse']

const ordersKey = (customerId: string | undefined) => [...customerKey(customerId), 'orders'] as const
export const orderKey = (customerId: string | undefined, id: string) => [...ordersKey(customerId), 'detail', id] as const

/** One page of the customer's orders, newest first. */
export function useOrders(page: number) {
  const customerId = useCustomerId()
  return useQuery({
    queryKey: [...ordersKey(customerId), 'list', page],
    queryFn: ({ signal }) => apiFetch<OrderPage>(`/api/orders?page=${page}&pageSize=${pageSize}`, { signal }),
    placeholderData: keepPreviousData,
    enabled: customerId !== undefined,
  })
}

/**
 * An order and the moment its answer arrived, read from `performance.now()`: a timer that only measures elapsed time
 * and does not change when the device's clock is set.
 */
export type ReceivedOrder = { order: OrderDetail; receivedAt: number }

async function receive(answer: Promise<OrderDetail>): Promise<ReceivedOrder> {
  const order = await answer
  return { order, receivedAt: performance.now() }
}

const orderPath = (id: string) => `/api/orders/${encodeURIComponent(id)}`

/**
 * With `pollEveryMs` an unpaid order is fetched again at that interval, also after a failed attempt, until its status
 * changes.
 */
export function useOrder(id: string, pollEveryMs?: number) {
  const customerId = useCustomerId()
  return useQuery({
    queryKey: orderKey(customerId, id),
    queryFn: ({ signal }) => receive(apiFetch<OrderDetail>(orderPath(id), { signal })),
    refetchInterval: ({ state }) =>
      pollEveryMs !== undefined && state.data?.order.status === 'PendingPayment' ? pollEveryMs : false,
    enabled: customerId !== undefined,
  })
}

/**
 * Whether a payment may still be started, by the server's clock at the time of the answer. The API decides for real: it
 * refuses an order that became overdue since.
 */
export function canStartPayment(order: OrderDetail): boolean {
  return order.status === 'PendingPayment' && Date.parse(order.expiresAt) > Date.parse(order.serverNow)
}

/** Cancels an unpaid order. The API answers with the cancelled order, which replaces the cached one. */
export function useCancelOrder(id: string) {
  const queryClient = useQueryClient()
  const customerId = useCustomerId()
  const queryKey = orderKey(customerId, id)
  return useMutation({
    mutationFn: () => receive(apiFetch<OrderDetail>(`${orderPath(id)}/cancel`, { method: 'POST' })),
    onSuccess: async (cancelled) => {
      await queryClient.cancelQueries({ queryKey }) // an older answer still on its way must not overwrite this one
      queryClient.setQueryData(queryKey, cancelled)
    },
    onError: (error) => {
      // The status changed in the meantime (another tab, a payment, expiry), so the order shown here is outdated. The
      // promise is returned so that the error appears together with the order's real status.
      if (error instanceof ApiError && error.status === 409) return queryClient.invalidateQueries({ queryKey })
    },
  })
}
