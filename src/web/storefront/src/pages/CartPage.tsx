import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { CartLineItem } from '../cart/CartLineItem'
import { useCart } from '../cart/useCart'
import { ErrorMessage } from '../components/ErrorMessage'
import { formatVnd } from '../lib/money'

export function CartPage() {
  const cart = useCart()
  const headingRef = useRef<HTMLHeadingElement>(null)
  const [announcement, setAnnouncement] = useState('')

  // The button that had the focus is gone with its line, so the focus moves to the heading.
  const lineRemoved = (name: string) => {
    setAnnouncement(`Đã xóa ${name} khỏi giỏ.`)
    headingRef.current?.focus()
  }

  return (
    <div>
      <title>Gearnix — Giỏ hàng</title>
      <h1 ref={headingRef} tabIndex={-1} className="text-2xl font-bold">
        Giỏ hàng
      </h1>
      <p role="status" className="mt-2 text-sm text-muted">
        {cart.isPending ? 'Đang tải giỏ hàng…' : announcement}
      </p>

      {/* A failed background refresh keeps the last known cart on screen. */}
      {cart.isError && cart.data === undefined && (
        <ErrorMessage error={cart.error} onRetry={() => void cart.refetch()} />
      )}

      {cart.data?.items.length === 0 && (
        <div className="mt-2 text-muted">
          <p>Giỏ hàng đang trống.</p>
          <Link to="/" className="mt-2 inline-block text-primary underline hover:text-primary-hover">
            Xem sản phẩm
          </Link>
        </div>
      )}

      {cart.data !== undefined && cart.data.items.length > 0 && (
        <>
          <ul className="mt-2 space-y-3">
            {cart.data.items.map((line) => (
              <CartLineItem key={line.skuId} line={line} onRemoved={lineRemoved} />
            ))}
          </ul>
          <p className="mt-4 text-right text-lg" aria-live="polite">
            Tổng cộng: <span className="font-bold text-primary">{formatVnd(cart.data.total)}</span>
          </p>
          {cart.data.items.some((line) => line.isAvailable) && (
            <p className="mt-4 text-right">
              <Link
                to="/checkout"
                className="inline-block rounded-md bg-primary px-6 py-2 font-medium text-white hover:bg-primary-hover"
              >
                Đặt hàng
              </Link>
            </p>
          )}
        </>
      )}
    </div>
  )
}
