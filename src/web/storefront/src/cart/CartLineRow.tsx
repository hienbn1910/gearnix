import { Link } from 'react-router'
import { StockStatusBadge } from '../components/StockStatusBadge'
import { formatVnd } from '../lib/money'
import { skuPath } from '../lib/skuPath'
import { type CartLine, cartErrorMessage, quantityOptions, useRemoveLine, useSetQuantity } from './useCart'

type Props = {
  line: CartLine
  /** Called after the line has left the cart, with the name to announce. */
  onRemoved: (name: string) => void
}

export function CartLineRow({ line, onRemoved }: Props) {
  const setQuantity = useSetQuantity(line.skuId)
  const name = `${line.productName} — ${line.variantName}`
  const removeLine = useRemoveLine(line.skuId, () => onRemoved(name))
  const quantityId = `quantity-${line.skuId}`
  const error = removeLine.error ?? setQuantity.error

  return (
    <li className="rounded-md border border-border bg-white p-4">
      <div className="flex flex-wrap items-start justify-between gap-x-6 gap-y-3">
        <div className="min-w-0 flex-1 basis-60">
          {line.isAvailable ? (
            <Link to={skuPath(line.productSlug, line.skuId)} className="font-semibold hover:text-primary-hover hover:underline">
              {line.productName}
            </Link>
          ) : (
            // The product page may be gone too, so there is nothing to link to.
            <span className="font-semibold">{line.productName}</span>
          )}
          <p className="text-sm text-muted">{line.variantName}</p>
          {line.isAvailable ? (
            <>
              {line.unitPrice !== null && <p className="mt-1 text-sm">Đơn giá: {formatVnd(line.unitPrice)}</p>}
              {line.stockStatus && (
                <div className="mt-2">
                  <StockStatusBadge status={line.stockStatus} />
                </div>
              )}
              {line.stockStatus === 'OutOfStock' && (
                <p className="mt-2 text-sm text-warning">
                  Sản phẩm đang hết hàng. Bạn vẫn có thể thử đặt, nhưng đơn có thể không được nhận.
                </p>
              )}
            </>
          ) : (
            <p className="mt-2 text-sm text-danger">Sản phẩm đã ngừng bán nên không được tính vào tổng tiền.</p>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-4">
          {line.isAvailable ? (
            <div>
              <label htmlFor={quantityId} className="mr-2 text-sm font-medium">
                Số lượng <span className="sr-only">{name}</span>
              </label>
              <select
                id={quantityId}
                // Shows the chosen quantity at once, and the cart's again if the API refuses it. Not disabled
                // meanwhile: that would take the keyboard focus away.
                value={setQuantity.isPending ? setQuantity.variables : Number(line.quantity)}
                onChange={(e) => {
                  removeLine.reset() // only the latest action's error is shown
                  setQuantity.mutate(Number(e.target.value))
                }}
                className="rounded-md border border-border bg-white px-3 py-2"
              >
                {quantityOptions.map((option) => (
                  <option key={option}>{option}</option>
                ))}
              </select>
            </div>
          ) : (
            <span className="text-sm text-muted">Số lượng: {line.quantity}</span>
          )}
          <button
            type="button"
            onClick={() => {
              setQuantity.reset()
              removeLine.mutate()
            }}
            disabled={removeLine.isPending}
            className="rounded-md border border-border px-3 py-2 hover:border-danger hover:text-danger disabled:text-muted"
          >
            Xóa <span className="sr-only">{name}</span>
          </button>
        </div>
      </div>

      {line.lineTotal !== null && (
        <p className="mt-3 text-right">
          Thành tiền: <span className="font-semibold">{formatVnd(line.lineTotal)}</span>
        </p>
      )}
      {error && (
        <p role="alert" className="mt-2 text-sm text-danger">
          {cartErrorMessage(error)}
        </p>
      )}
    </li>
  )
}
