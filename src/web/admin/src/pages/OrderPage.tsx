import { useRef } from 'react'
import { Link, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { Roles } from '../auth/roles'
import { useCurrentUser } from '../auth/useCurrentUser'
import { ErrorMessage } from '../components/ErrorMessage'
import { ledgerPath } from '../inventory/stockFilters'
import { formatDateTime } from '../lib/dates'
import { errorMessage } from '../lib/messages'
import { formatVnd } from '../lib/money'
import { OrderAction } from '../orders/OrderAction'
import { OrderStatusBadge } from '../orders/OrderStatusBadge'
import { type StaffOrder, useChangeOrder, useOrder } from '../orders/useOrders'
import { NotFoundPage } from './NotFoundPage'

/**
 * One order: what to pack, where to send it and what happened so far (Workflow.md §12.2). Warehouse staff ship and
 * complete it here; Admins only read (separation of duties, §3).
 */
export function OrderPage() {
  const { id = '' } = useParams()
  const order = useOrder(id)

  if (order.isPending) {
    return (
      <p role="status" className="text-muted">
        Đang tải đơn hàng…
      </p>
    )
  }

  if (order.isError && order.error instanceof ApiError && order.error.status === 404) return <NotFoundPage />

  // A failed background refresh keeps the last known order on screen.
  if (order.data === undefined) {
    return <ErrorMessage error={order.error} onRetry={() => void order.refetch()} />
  }

  // The key resets the confirmation and messages when another order opens.
  return <OrderDetails key={id} order={order.data} />
}

function OrderDetails({ order }: { order: StaffOrder }) {
  const changeOrder = useChangeOrder(order.id)
  const headingRef = useRef<HTMLHeadingElement>(null)
  // Only Warehouse staff move goods; the API checks it again.
  const canChange = useCurrentUser().data?.role === Roles.warehouseStaff

  const change = (action: 'ship' | 'complete') =>
    // The confirm button lost the focus when it was disabled, and is gone after a status change: continue at the heading.
    changeOrder.mutate(action, { onSettled: () => headingRef.current?.focus() })

  return (
    <article>
      <title>{`Gearnix Admin — Đơn hàng ${order.orderNumber}`}</title>
      <nav aria-label="Vị trí" className="text-sm text-muted">
        <Link to="/orders" className="hover:text-primary-hover hover:underline">
          Đơn hàng
        </Link>
        {` / ${order.orderNumber}`}
      </nav>
      <div className="mt-2 flex flex-wrap items-center gap-3">
        <h1 ref={headingRef} tabIndex={-1} className="text-2xl font-bold">
          Đơn hàng {order.orderNumber}
        </h1>
        <OrderStatusBadge status={order.status} />
      </div>
      <p className="mt-1 text-muted">
        Khách hàng: {order.customerName ?? '—'} · Kho: {order.warehouseCode}
      </p>

      <div aria-live="polite">
        {changeOrder.isSuccess && (
          <p className="mt-4 text-success">
            {changeOrder.variables === 'ship' ? 'Đã xuất kho đơn hàng.' : 'Đã hoàn tất đơn hàng.'}
          </p>
        )}
        {changeOrder.isError && <p className="mt-4 text-danger">{errorMessage(changeOrder.error)}</p>}
      </div>

      {canChange && order.status === 'Paid' && (
        <div className="mt-4">
          <OrderAction
            key="ship"
            label="Xuất kho"
            question={`Hàng của đơn này đã rời kho ${order.warehouseCode}? Tồn kho sẽ bị trừ và không hoàn tác được.`}
            confirmLabel="Xác nhận xuất kho"
            pendingLabel="Đang xuất kho…"
            onConfirm={() => change('ship')}
            isPending={changeOrder.isPending}
          />
        </div>
      )}
      {canChange && order.status === 'Shipped' && (
        <div className="mt-4">
          <OrderAction
            key="complete"
            label="Hoàn tất"
            question="Khách đã nhận được hàng? Đơn đã hoàn tất không đổi lại được."
            confirmLabel="Xác nhận hoàn tất"
            pendingLabel="Đang hoàn tất…"
            onConfirm={() => change('complete')}
            isPending={changeOrder.isPending}
          />
        </div>
      )}

      <OrderLines order={order} />

      <div className="mt-6 grid gap-6 sm:grid-cols-2">
        <section aria-labelledby="shipping-heading">
          <h2 id="shipping-heading" className="text-lg font-semibold">
            Giao đến
          </h2>
          <address className="mt-2 break-words not-italic">
            {order.shippingName}
            <br />
            {order.shippingPhone}
            <br />
            {order.shippingAddress}, {order.shippingCity}
          </address>
        </section>
        <OrderHistory order={order} />
      </div>
    </article>
  )
}

/** Names and prices as they were at checkout (Glossary: Snapshot). */
function OrderLines({ order }: { order: StaffOrder }) {
  return (
    <section aria-labelledby="lines-heading" className="mt-6">
      <h2 id="lines-heading" className="text-lg font-semibold">
        Sản phẩm trong đơn
      </h2>
      {/* `relative` keeps the hidden heading of the last column inside the scroll area, so a phone's page never scrolls sideways. */}
      <div className="relative mt-2 overflow-x-auto">
        <table className="w-full border-collapse bg-white text-left">
          <thead>
            <tr className="border-b border-border">
              <th scope="col" className="p-2">SKU</th>
              <th scope="col" className="p-2">Sản phẩm</th>
              <th scope="col" className="p-2 text-right">Số lượng</th>
              <th scope="col" className="p-2 text-right">Đơn giá</th>
              <th scope="col" className="p-2 text-right">Thành tiền</th>
              <th scope="col" className="p-2">
                <span className="sr-only">Thao tác</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {order.lines.map((line) => (
              <tr key={line.skuId} className="border-b border-border">
                <td className="p-2 font-medium">{line.skuCode}</td>
                <td className="p-2">
                  {line.productName}
                  <span className="block text-sm text-muted">{line.variantName}</span>
                </td>
                <td className="p-2 text-right font-semibold">{line.quantity}</td>
                <td className="p-2 text-right whitespace-nowrap">{formatVnd(line.unitPrice)}</td>
                <td className="p-2 text-right whitespace-nowrap">{formatVnd(line.lineTotal)}</td>
                <td className="p-2 text-right whitespace-nowrap">
                  <Link
                    to={ledgerPath(line.skuId, order.warehouseId)}
                    className="text-primary underline hover:text-primary-hover"
                    aria-label={`Sổ kho của ${line.skuCode} tại ${order.warehouseCode}`}
                  >
                    Sổ kho
                  </Link>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="mt-3 text-right text-lg">
        Tổng cộng: <span className="font-bold">{formatVnd(order.total)}</span>
      </p>
    </section>
  )
}

/** When the order entered each status, in the order it happened. */
function OrderHistory({ order }: { order: StaffOrder }) {
  const events = [
    { label: 'Đặt hàng', at: order.createdAt },
    { label: 'Thanh toán', at: order.paidAt },
    { label: 'Xuất kho', at: order.shippedAt },
    { label: 'Hoàn tất', at: order.completedAt },
    { label: 'Khách hủy', at: order.cancelledAt },
    { label: 'Hết hạn', at: order.expiredAt },
  ]
  return (
    <section aria-labelledby="history-heading">
      <h2 id="history-heading" className="text-lg font-semibold">
        Lịch sử
      </h2>
      <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
        {events.map(
          ({ label, at }) =>
            at && (
              <div key={label} className="contents">
                <dt className="text-muted">{label}</dt>
                <dd>{formatDateTime(at)}</dd>
              </div>
            ),
        )}
        {order.status === 'PendingPayment' && (
          <div className="contents">
            <dt className="text-muted">Hạn thanh toán</dt>
            <dd>{formatDateTime(order.expiresAt)}</dd>
          </div>
        )}
      </dl>
    </section>
  )
}
