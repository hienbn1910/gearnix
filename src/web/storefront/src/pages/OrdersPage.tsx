import { Link, useSearchParams } from 'react-router'
import { ErrorMessage } from '../components/ErrorMessage'
import { Pagination } from '../components/Pagination'
import { formatDateTime } from '../lib/dates'
import { formatVnd } from '../lib/money'
import { pageSize, readPage } from '../lib/paging'
import { OrderStatusBadge } from '../orders/OrderStatusBadge'
import { useOrders } from '../orders/useOrders'

const searchFor = (page: number) => (page > 1 ? `?page=${page}` : '')

export function OrdersPage() {
  const [searchParams] = useSearchParams()
  const page = readPage(searchParams)
  const orders = useOrders(page)
  const totalCount = Number(orders.data?.totalCount ?? 0)

  return (
    <div>
      <title>Gearnix — Đơn của tôi</title>
      <h1 className="text-2xl font-bold">Đơn của tôi</h1>

      {orders.isPending && (
        <p role="status" className="mt-4 text-muted">
          Đang tải đơn hàng…
        </p>
      )}

      {orders.isError && (
        <div className="mt-4">
          <ErrorMessage error={orders.error} onRetry={() => void orders.refetch()} />
        </div>
      )}

      {orders.isSuccess && orders.data.items.length === 0 && (
        <div className="mt-4 text-muted">
          <p>{totalCount === 0 ? 'Bạn chưa có đơn hàng nào.' : 'Trang này không có đơn hàng.'}</p>
          <Link to={totalCount === 0 ? '/' : '/orders'} className="mt-2 inline-block text-primary underline hover:text-primary-hover">
            {totalCount === 0 ? 'Xem sản phẩm' : 'Về trang đầu'}
          </Link>
        </div>
      )}

      {orders.isSuccess && orders.data.items.length > 0 && (
        <>
          <p className="mt-2 text-sm text-muted" aria-live="polite">
            {orders.isPlaceholderData ? 'Đang tải…' : `${totalCount} đơn hàng`}
          </p>
          <ul className="mt-4 space-y-3">
            {orders.data.items.map((order) => (
              <li
                key={order.id}
                className="flex flex-wrap items-center justify-between gap-x-6 gap-y-2 rounded-md border border-border bg-white p-4"
              >
                <div>
                  <Link to={`/orders/${order.id}`} className="font-semibold text-primary hover:text-primary-hover hover:underline">
                    {order.orderNumber}
                  </Link>
                  <p className="text-sm text-muted">
                    Đặt lúc {formatDateTime(order.createdAt)} · {order.itemCount} loại sản phẩm
                  </p>
                </div>
                <div className="flex flex-wrap items-center gap-4">
                  <OrderStatusBadge status={order.status} />
                  <span className="font-semibold">{formatVnd(order.total)}</span>
                </div>
              </li>
            ))}
          </ul>
        </>
      )}

      {orders.isSuccess && (
        <Pagination page={page} totalPages={Math.ceil(totalCount / pageSize)} searchFor={searchFor} />
      )}
    </div>
  )
}
