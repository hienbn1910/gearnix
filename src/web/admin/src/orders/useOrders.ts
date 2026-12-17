import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch, type components } from '../api/client'
import { adminStockKey } from '../inventory/stockFilters'
import { type OrderFilters, toOrdersApiQuery } from './orderFilters'

type OrderPage = components['schemas']['PagedResponseOfStaffOrderItem']
type OrderStatusResponse = components['schemas']['OrderStatusResponse']
export type StaffOrder = components['schemas']['StaffOrderDetail']

const adminOrdersKey = ['admin', 'orders'] as const

const orderPath = (id: string) => `/api/admin/orders/${encodeURIComponent(id)}`

const orderListKey = (filters: OrderFilters) => [...adminOrdersKey, 'list', filters.status, filters.page] as const
const orderDetailKey = (id: string) => [...adminOrdersKey, 'detail', id] as const

/** One page of every customer's orders in one status. */
export function useOrders(filters: OrderFilters) {
  return useQuery({
    queryKey: orderListKey(filters),
    queryFn: ({ signal }) => apiFetch<OrderPage>(`/api/admin/orders?${toOrdersApiQuery(filters)}`, { signal }),
    // The last page stays on screen while the next one loads, but never under the name of another status.
    placeholderData: (previous, previousQuery) =>
      previousQuery?.queryKey[3] === filters.status ? previous : undefined,
  })
}

export function useOrder(id: string) {
  return useQuery({
    queryKey: orderDetailKey(id),
    queryFn: ({ signal }) => apiFetch<StaffOrder>(orderPath(id), { signal }),
  })
}

/**
 * Ships or completes an order (Warehouse staff only; the API checks it). Orders and stock are read again afterwards, also
 * when it failed: a colleague may have been faster, or the answer may have been lost on its way. The promise is returned,
 * so the result appears together with the order's real status.
 */
export function useChangeOrder(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (action: 'ship' | 'complete') =>
      apiFetch<OrderStatusResponse>(`${orderPath(id)}/${action}`, { method: 'POST' }),
    // Kept even if reading the order again fails, so a done action is never offered a second time.
    onSuccess: ({ status }) =>
      queryClient.setQueryData<StaffOrder>(orderDetailKey(id), (order) => order && { ...order, status }),
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: adminOrdersKey }),
        queryClient.invalidateQueries({ queryKey: adminStockKey }),
      ]),
  })
}
