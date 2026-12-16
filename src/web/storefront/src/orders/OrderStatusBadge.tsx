import type { components } from '../api/client'

type OrderStatus = components['schemas']['OrderStatus']

// The words carry the meaning; the colour only repeats it.
const labels: Record<OrderStatus, { text: string; className: string }> = {
  PendingPayment: { text: 'Chờ thanh toán', className: 'bg-warning-surface text-warning' },
  Paid: { text: 'Đã thanh toán', className: 'bg-success-surface text-success' },
  Shipped: { text: 'Đang giao hàng', className: 'bg-success-surface text-success' },
  Completed: { text: 'Hoàn thành', className: 'bg-success-surface text-success' },
  Cancelled: { text: 'Đã hủy', className: 'bg-neutral-surface text-muted' },
  Expired: { text: 'Đã hết hạn', className: 'bg-neutral-surface text-muted' },
}

export function OrderStatusBadge({ status }: { status: OrderStatus }) {
  const label = labels[status]
  return <span className={`inline-block rounded-md px-2 py-1 text-sm font-medium ${label.className}`}>{label.text}</span>
}
