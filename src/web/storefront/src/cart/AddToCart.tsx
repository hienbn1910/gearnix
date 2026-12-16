import { type FormEvent, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { isCustomer, useCurrentUser } from '../auth/useCurrentUser'
import { withReturnTo } from '../lib/returnTo'
import { cartErrorMessage, maxQuantityPerSku, quantityOptions, useAddToCart } from './useCart'

type Props = {
  skuId: string
  /** Where to come back to after sign-in. */
  productPath: string
}

/** The quantity and "add to cart" of the selected SKU. */
export function AddToCart({ skuId, productPath }: Props) {
  const navigate = useNavigate()
  const currentUser = useCurrentUser()
  const addToCart = useAddToCart(skuId)
  const [quantity, setQuantity] = useState(1)

  if (currentUser.data && !isCustomer(currentUser.data)) {
    return <p className="mt-4 text-muted">Chỉ tài khoản khách hàng mới mua hàng được.</p>
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (!currentUser.data) {
      void navigate(withReturnTo('/login', productPath))
      return
    }
    addToCart.mutate(quantity)
  }

  return (
    <form onSubmit={submit} className="mt-4">
      <div className="flex flex-wrap items-end gap-3">
        <div>
          <label htmlFor="quantity" className="block text-sm font-medium">
            Số lượng
          </label>
          <select
            id="quantity"
            value={quantity}
            onChange={(e) => setQuantity(Number(e.target.value))}
            className="mt-1 rounded-md border border-border bg-white px-3 py-2"
          >
            {quantityOptions.map((option) => (
              <option key={option}>{option}</option>
            ))}
          </select>
        </div>
        <button
          type="submit"
          disabled={addToCart.isPending || currentUser.isPending}
          className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
        >
          {addToCart.isPending ? 'Đang thêm…' : 'Thêm vào giỏ'}
        </button>
      </div>

      <div aria-live="polite" className="mt-3">
        {addToCart.data?.added === true && (
          <p className="text-success">
            Đã thêm vào giỏ.{' '}
            <Link to="/cart" className="text-primary underline hover:text-primary-hover">
              Xem giỏ hàng
            </Link>
          </p>
        )}
        {addToCart.data?.added === false && (
          <p className="text-danger">
            Mỗi loại sản phẩm mua tối đa {maxQuantityPerSku} chiếc, giỏ của bạn đã có {addToCart.data.quantityInCart}{' '}
            chiếc nên chưa thêm được.{' '}
            <Link to="/cart" className="text-primary underline hover:text-primary-hover">
              Xem giỏ hàng
            </Link>
          </p>
        )}
        {addToCart.isError && <p className="text-danger">{cartErrorMessage(addToCart.error)}</p>}
      </div>
    </form>
  )
}
