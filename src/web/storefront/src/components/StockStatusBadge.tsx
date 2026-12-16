import type { components } from '../api/client'

// The OpenAPI document lists null among the values because a cart line's status can be missing; a badge always has one.
type StockStatus = NonNullable<components['schemas']['StockStatus']>

// The words carry the meaning; the colour only repeats it (it is never the only signal).
const labels: Record<StockStatus, { text: string; className: string }> = {
  InStock: { text: 'Còn hàng', className: 'bg-success-surface text-success' },
  LowStock: { text: 'Sắp hết hàng', className: 'bg-warning-surface text-warning' },
  OutOfStock: { text: 'Hết hàng', className: 'bg-neutral-surface text-muted' },
}

/** What a customer sees instead of a quantity (Glossary: Stock status). */
export function StockStatusBadge({ status }: { status: StockStatus }) {
  const label = labels[status]
  return <span className={`inline-block rounded-md px-2 py-1 text-sm font-medium ${label.className}`}>{label.text}</span>
}
