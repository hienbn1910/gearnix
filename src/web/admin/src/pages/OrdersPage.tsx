import { Link, useNavigate, useSearchParams } from 'react-router'
import { ErrorMessage } from '../components/ErrorMessage'
import { Pagination } from '../components/Pagination'
import { formatDateTime } from '../lib/dates'
import { formatVnd } from '../lib/money'
import {
  orderPageSize,
  orderStatusLabels,
  orderStatuses,
  ordersPath,
  readOrderFilters,
} from '../orders/orderFilters'
import { useOrders } from '../orders/useOrders'

/**
 * Every customer's orders in one status (Warehouse staff and Admins, Workflow.md §12.2). Opens on the paid orders, which
 * wait to be shipped, the one waiting longest first.
 */
export function OrdersPage() {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const filters = readOrderFilters(searchParams)
  const orders = useOrders(filters)
  const totalPages = orders.data ? Math.ceil(Number(orders.data.totalCount) / orderPageSize) : 0
  const statusLabel = orderStatusLabels[filters.status]

  return (
    <div>
      <title>{`Gearnix Admin — Đơn hàng: ${statusLabel}`}</title>
      <h1 className="text-2xl font-bold">Đơn hàng</h1>

      <nav aria-label="Trạng thái đơn hàng" className="mt-4 flex flex-wrap gap-2">
        {orderStatuses.map((status) => {
          const isCurrent = status === filters.status
          return (
            <Link
              key={status}
              to={ordersPath({ status, page: 1 })}
              aria-current={isCurrent ? 'page' : undefined}
              className={`rounded-md border px-3 py-2 ${
                isCurrent
                  ? 'border-primary bg-primary font-medium text-white'
                  : 'border-border bg-white hover:border-primary hover:text-primary-hover'
              }`}
            >
              {orderStatusLabels[status]}
            </Link>
          )
        })}
      </nav>

      <div className="mt-4">
        {orders.isPending && (
          <p role="status" className="text-muted">
            Đang tải đơn hàng…
          </p>
        )}
        {orders.isError && <ErrorMessage error={orders.error} onRetry={() => void orders.refetch()} />}
        {orders.isSuccess && orders.data.items.length === 0 && (
          <p className="text-muted">
            {Number(orders.data.totalCount) === 0
              ? `Không có đơn hàng nào ở trạng thái “${statusLabel}”.`
              : 'Trang này không có đơn hàng.'}
          </p>
        )}

        {orders.isSuccess && orders.data.items.length > 0 && (
          <>
            <p className="text-sm text-muted" aria-live="polite">
              {orders.isPlaceholderData ? 'Đang tải…' : `${orders.data.totalCount} đơn hàng`}
            </p>
            <div className="mt-2 overflow-x-auto">
              <table className="w-full border-collapse bg-white text-left">
                <thead>
                  <tr className="border-b border-border">
                    <th scope="col" className="p-2">Mã đơn</th>
                    <th scope="col" className="p-2">Đặt lúc</th>
                    <th scope="col" className="p-2">Khách hàng</th>
                    <th scope="col" className="p-2">Kho</th>
                    <th scope="col" className="p-2 text-right">Số dòng hàng</th>
                    <th scope="col" className="p-2 text-right">Tổng tiền</th>
                  </tr>
                </thead>
                <tbody>
                  {orders.data.items.map((order) => (
                    <tr key={order.id} className="border-b border-border">
                      <td className="p-2 whitespace-nowrap">
                        <Link
                          to={`/orders/${order.id}`}
                          className="font-medium text-primary underline hover:text-primary-hover"
                        >
                          {order.orderNumber}
                        </Link>
                      </td>
                      <td className="p-2 whitespace-nowrap">{formatDateTime(order.createdAt)}</td>
                      <td className="p-2">{order.customerName ?? '—'}</td>
                      <td className="p-2">{order.warehouseCode}</td>
                      <td className="p-2 text-right">{order.itemCount}</td>
                      <td className="p-2 text-right whitespace-nowrap">{formatVnd(order.total)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}

        {orders.isSuccess && (
          <Pagination
            page={filters.page}
            totalPages={totalPages}
            onPage={(page) => void navigate(ordersPath({ ...filters, page }))}
          />
        )}
      </div>
    </div>
  )
}
