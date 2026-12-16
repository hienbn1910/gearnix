import { useRef, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { ErrorMessage } from '../components/ErrorMessage'
import { formatDateTime } from '../lib/dates'
import { errorMessage } from '../lib/messages'
import { formatVnd } from '../lib/money'
import { CancelOrder } from '../orders/CancelOrder'
import { OrderStatusBadge } from '../orders/OrderStatusBadge'
import { PaymentDeadline } from '../orders/PaymentDeadline'
import { type OrderDetail, type ReceivedOrder, canStartPayment, useCancelOrder, useOrder } from '../orders/useOrders'
import { StartPayment } from '../payments/StartPayment'
import { NotFoundPage } from './NotFoundPage'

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

  // Someone else's order answers 404 too, so the page cannot say more than this (Glossary: IDOR).
  if (order.isError && order.error instanceof ApiError && order.error.status === 404) {
    return <NotFoundPage title="Không tìm thấy đơn hàng" text="Đơn hàng này không tồn tại hoặc không phải của bạn." />
  }

  // A failed background refresh keeps the last known order on screen.
  if (order.data === undefined) {
    return <ErrorMessage error={order.error} onRetry={() => void order.refetch()} />
  }

  // The key resets the confirmation and messages when another order opens.
  return <OrderDetails key={id} received={order.data} reload={() => void order.refetch()} />
}

function OrderDetails({ received, reload }: { received: ReceivedOrder; reload: () => void }) {
  const { order } = received
  const cancelOrder = useCancelOrder(order.id)
  const headingRef = useRef<HTMLHeadingElement>(null)
  const [paymentRefusal, setPaymentRefusal] = useState<ApiError | null>(null)

  const cancel = () =>
    // The confirm button lost the focus when it was disabled, and is gone after a status change: continue at the heading.
    cancelOrder.mutate(undefined, { onSettled: () => headingRef.current?.focus() })

  return (
    <article>
      <title>{`Gearnix — Đơn hàng ${order.orderNumber}`}</title>
      <Link to="/orders" className="text-sm text-muted hover:text-primary-hover hover:underline">
        ← Đơn của tôi
      </Link>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <h1 ref={headingRef} tabIndex={-1} className="text-2xl font-bold">
          Đơn hàng {order.orderNumber}
        </h1>
        <OrderStatusBadge status={order.status} />
      </div>
      <p className="mt-1 text-sm text-muted">Đặt lúc {formatDateTime(order.createdAt)}</p>

      <div aria-live="polite">
        {cancelOrder.isSuccess && <p className="mt-4 text-success">Đã hủy đơn hàng.</p>}
        {paymentRefusal && !cancelOrder.isSuccess && (
          <p className="mt-4 text-danger">{errorMessage(paymentRefusal)}</p>
        )}
        {cancelOrder.isError && <p className="mt-4 text-danger">{errorMessage(cancelOrder.error)}</p>}
      </div>

      {order.status === 'PendingPayment' && (
        <section aria-label="Thanh toán" className="mt-4 space-y-3">
          <PaymentDeadline received={received} onDeadline={reload} />
          {canStartPayment(order) && (
            <StartPayment
              orderId={order.id}
              label="Thanh toán"
              disabled={cancelOrder.isPending}
              onRefused={(error) => {
                setPaymentRefusal(error)
                headingRef.current?.focus() // the button is about to disappear
              }}
            />
          )}
          <CancelOrder onCancel={cancel} isPending={cancelOrder.isPending} />
        </section>
      )}

      <OrderLines order={order} />

      <section aria-labelledby="shipping-heading" className="mt-6">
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
    </article>
  )
}

/** Names and prices as they were at checkout (Glossary: Snapshot), so there are no links to today's products. */
function OrderLines({ order }: { order: OrderDetail }) {
  return (
    <section aria-labelledby="lines-heading" className="mt-6">
      <h2 id="lines-heading" className="text-lg font-semibold">
        Sản phẩm
      </h2>
      <ul className="mt-2 divide-y divide-border rounded-md border border-border bg-white">
        {order.lines.map((line) => (
          <li key={line.skuId} className="flex flex-wrap justify-between gap-x-6 gap-y-1 p-4">
            <div>
              <p className="font-medium">{line.productName}</p>
              <p className="text-sm text-muted">
                {line.variantName} · Mã: {line.skuCode}
              </p>
              <p className="text-sm">
                {formatVnd(line.unitPrice)} × {line.quantity}
              </p>
            </div>
            <p className="font-semibold">{formatVnd(line.lineTotal)}</p>
          </li>
        ))}
      </ul>
      <p className="mt-3 text-right text-lg">
        Tổng cộng: <span className="font-bold text-primary">{formatVnd(order.total)}</span>
      </p>
    </section>
  )
}
