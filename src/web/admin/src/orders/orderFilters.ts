import type { components } from '../api/client'

export type OrderStatus = components['schemas']['OrderStatus']

/** The tabs of the order list: what waits for staff comes first. The API lists one status at a time. */
export const orderStatuses: OrderStatus[] = ['Paid', 'Shipped', 'PendingPayment', 'Completed', 'Cancelled', 'Expired']

export const orderStatusLabels: Record<OrderStatus, string> = {
  Paid: 'Đã thanh toán',
  Shipped: 'Đang giao hàng',
  PendingPayment: 'Chờ thanh toán',
  Completed: 'Hoàn thành',
  Cancelled: 'Đã hủy',
  Expired: 'Đã hết hạn',
}

// The status and the page live in the address bar, like the other lists, so refresh, Back and shared links keep them.
// Anything invalid in the address is dropped.

export type OrderFilters = {
  status: OrderStatus
  page: number
}

const defaultStatus: OrderStatus = 'Paid'
export const orderPageSize = 20
const maxPage = 10_000

export function readOrderFilters(params: URLSearchParams): OrderFilters {
  const pageText = params.get('page') ?? ''
  const page = /^\d{1,5}$/.test(pageText) ? Number(pageText) : 1
  return {
    status: orderStatuses.find((status) => status === params.get('status')) ?? defaultStatus,
    page: page >= 1 && page <= maxPage ? page : 1,
  }
}

/** The address of the order list with these filters, without default values. */
export function ordersPath(filters: OrderFilters): string {
  const params = new URLSearchParams()
  if (filters.status !== defaultStatus) params.set('status', filters.status)
  if (filters.page > 1) params.set('page', String(filters.page))
  const query = params.toString()
  return query === '' ? '/orders' : `/orders?${query}`
}

/** The `GET /api/admin/orders` query string. */
export function toOrdersApiQuery(filters: OrderFilters): string {
  return new URLSearchParams({
    status: filters.status,
    page: String(filters.page),
    pageSize: String(orderPageSize),
  }).toString()
}
