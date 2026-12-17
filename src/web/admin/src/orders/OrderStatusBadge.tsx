import { type OrderStatus, orderStatusLabels } from './orderFilters'

// The words carry the meaning; the colour only repeats it.
const colours: Record<OrderStatus, string> = {
  PendingPayment: 'bg-warning-surface text-warning',
  Paid: 'bg-success-surface text-success',
  Shipped: 'bg-success-surface text-success',
  Completed: 'bg-success-surface text-success',
  Cancelled: 'bg-neutral-surface text-muted',
  Expired: 'bg-neutral-surface text-muted',
}

export function OrderStatusBadge({ status }: { status: OrderStatus }) {
  return (
    <span className={`inline-block rounded-md px-2 py-1 text-sm font-medium ${colours[status]}`}>
      {orderStatusLabels[status]}
    </span>
  )
}
