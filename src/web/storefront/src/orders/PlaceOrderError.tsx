import { Link } from 'react-router'
import { ApiError } from '../api/client'
import { errorMessage } from '../lib/messages'
import type { ConfirmedOrder } from './usePlaceOrder'

type Props = {
  error: Error
  order: ConfirmedOrder
  /** An earlier request got no answer, so the order may exist. */
  mayHaveBeenPlaced: boolean
}

/** Why the order was not placed, and what to do next. */
export function PlaceOrderError({ error, order, mayHaveBeenPlaced }: Props) {
  const code = error instanceof ApiError ? error.code : undefined
  const skuIds = error instanceof ApiError ? error.skuIds : []
  const affectedLines = order.lines.filter((line) => skuIds.includes(line.skuId))
  const changeCart = code === 'out_of_stock' || code === 'sku_unavailable'
  const seeOrders = code === 'too_many_pending_orders' || code === 'idempotency_key_reused' || mayHaveBeenPlaced
  const linkClass = 'mt-2 inline-block font-medium underline'

  return (
    <div role="alert" className="rounded-md border border-danger bg-danger-surface p-4 text-danger">
      <p>{errorMessage(error)}</p>
      {mayHaveBeenPlaced && (
        <p className="mt-2">
          Đơn hàng có thể đã được tạo. Bạn cứ bấm “Đặt hàng” lại: hệ thống sẽ không tạo đơn thứ hai. Nếu muốn sửa thông
          tin, hãy xem lại đơn của bạn trước.
        </p>
      )}
      {affectedLines.length > 0 && (
        <ul className="mt-2 list-disc pl-5">
          {affectedLines.map((line) => (
            <li key={line.skuId}>
              {line.productName} — {line.variantName}
            </li>
          ))}
        </ul>
      )}
      {changeCart && (
        <Link to="/cart" className={linkClass}>
          Sửa giỏ hàng
        </Link>
      )}
      {seeOrders && (
        <Link to="/orders" className={linkClass}>
          Xem đơn của tôi
        </Link>
      )}
    </div>
  )
}
