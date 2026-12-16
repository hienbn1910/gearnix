import { type FormEvent, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { z } from 'zod'
import { useCurrentUser } from '../auth/useCurrentUser'
import { type CartLine, useCart } from '../cart/useCart'
import { ErrorMessage } from '../components/ErrorMessage'
import { FormField } from '../components/FormField'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { formatVnd } from '../lib/money'
import { PlaceOrderError } from '../orders/PlaceOrderError'
import { type ShippingDetails, usePlaceOrder } from '../orders/usePlaceOrder'

// The API's limits (Workflow.md §8.1), so most mistakes are found before anything is sent.
const requiredText = (missing: string, maxLength: number) =>
  z.string().trim().min(1, missing).max(maxLength, `Tối đa ${maxLength} ký tự.`)

const shippingSchema = z.object({
  shippingName: requiredText('Vui lòng nhập họ tên người nhận.', 100),
  shippingPhone: requiredText('Vui lòng nhập số điện thoại.', 20),
  shippingAddress: requiredText('Vui lòng nhập địa chỉ.', 200),
  shippingCity: requiredText('Vui lòng nhập tỉnh hoặc thành phố.', 100),
})

// The cities of the seeded warehouses. The server prefers a warehouse in the same city and compares the text, so a
// suggestion helps the customer write it the same way; any other city is fine too.
const suggestedCities = ['Hà Nội', 'TP.HCM', 'Đà Nẵng']

export function CheckoutPage() {
  const cart = useCart()

  return (
    <div>
      <title>Gearnix — Đặt hàng</title>
      <h1 className="text-2xl font-bold">Đặt hàng</h1>
      <div className="mt-4">
        {cart.data !== undefined ? (
          <CheckoutForm cartLines={cart.data.items} cartTotal={cart.data.total} />
        ) : cart.isError ? (
          <ErrorMessage error={cart.error} onRetry={() => void cart.refetch()} />
        ) : (
          <p role="status" className="text-muted">
            Đang tải giỏ hàng…
          </p>
        )}
      </div>
    </div>
  )
}

function CheckoutForm({ cartLines, cartTotal }: { cartLines: CartLine[]; cartTotal: number | string }) {
  const navigate = useNavigate()
  const { data: user } = useCurrentUser()
  const placeOrder = usePlaceOrder()
  const [shipping, setShipping] = useState<ShippingDetails>({
    shippingName: user?.fullName ?? '',
    shippingPhone: '',
    shippingAddress: '',
    shippingCity: '',
  })
  const [errors, setErrors] = useState<FieldErrors>({})

  // While the order may already exist, the customer can only repeat exactly what they confirmed. The cart cannot be
  // used for that: if the order was created, its lines have left the cart. A changed request would get a new key, and
  // could become a second order.
  const confirmed = placeOrder.isPending || placeOrder.mayHaveBeenPlaced ? placeOrder.variables : undefined
  const lines = confirmed?.lines ?? cartLines.filter((line) => line.isAvailable)
  const total = confirmed?.total ?? cartTotal

  if (placeOrder.isSuccess) {
    return (
      <p role="status" className="text-muted">
        Đặt hàng thành công. Đang mở đơn hàng…
      </p>
    )
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result = shippingSchema.safeParse(shipping)
    if (!result.success) {
      const fieldErrors = zodFieldErrors(result.error)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})
    placeOrder.mutate(
      { lines, total, shipping: result.data },
      {
        onSuccess: (order) => void navigate(`/orders/${order.id}`, { replace: true }),
        onError: (error) => setErrors(apiFieldErrors(error)),
      },
    )
  }

  const field = (name: keyof ShippingDetails) => ({
    id: name,
    value: shipping[name],
    onChange: (event: { target: { value: string } }) => setShipping({ ...shipping, [name]: event.target.value }),
    error: errors[name],
  })

  return (
    <div className="space-y-4">
      {placeOrder.isError && (
        <PlaceOrderError
          error={placeOrder.error}
          order={placeOrder.variables}
          mayHaveBeenPlaced={placeOrder.mayHaveBeenPlaced}
        />
      )}

      {lines.length === 0 ? (
        <div className="text-muted">
          <p>Giỏ hàng không có sản phẩm nào để đặt.</p>
          <Link to="/cart" className="mt-2 inline-block text-primary underline hover:text-primary-hover">
            Về giỏ hàng
          </Link>
        </div>
      ) : (
        <form onSubmit={submit} noValidate className="grid gap-6 md:grid-cols-2">
          <fieldset disabled={confirmed !== undefined} className="min-w-0 space-y-4">
            <legend className="text-lg font-semibold">Thông tin giao hàng</legend>
            <FormField label="Họ tên người nhận" autoComplete="name" {...field('shippingName')} />
            <FormField label="Số điện thoại" type="tel" autoComplete="tel" {...field('shippingPhone')} />
            <FormField label="Địa chỉ" autoComplete="street-address" {...field('shippingAddress')} />
            <FormField label="Tỉnh / Thành phố" list="cities" {...field('shippingCity')} />
            <datalist id="cities">
              {suggestedCities.map((city) => (
                <option key={city} value={city} />
              ))}
            </datalist>
          </fieldset>

          <section aria-labelledby="lines-heading" className="min-w-0">
            <h2 id="lines-heading" className="text-lg font-semibold">
              Sản phẩm
            </h2>
            <ul className="mt-2 divide-y divide-border rounded-md border border-border bg-white">
              {lines.map((line) => (
                <li key={line.skuId} className="p-4">
                  <div className="flex flex-wrap justify-between gap-x-6 gap-y-1">
                    <div>
                      <p className="font-medium">{line.productName}</p>
                      <p className="text-sm text-muted">
                        {line.variantName} × {line.quantity}
                      </p>
                    </div>
                    {line.lineTotal !== null && <p className="font-semibold">{formatVnd(line.lineTotal)}</p>}
                  </div>
                  {line.stockStatus === 'OutOfStock' && (
                    <p className="mt-1 text-sm text-warning">Sản phẩm đang hết hàng, đơn có thể không được nhận.</p>
                  )}
                </li>
              ))}
            </ul>
            <p className="mt-3 text-right text-lg">
              Tổng cộng: <span className="font-bold text-primary">{formatVnd(total)}</span>
            </p>
            <button
              type="submit"
              disabled={placeOrder.isPending}
              className="mt-4 w-full rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
            >
              {placeOrder.isPending ? 'Đang đặt hàng…' : 'Đặt hàng'}
            </button>
          </section>
        </form>
      )}
    </div>
  )
}
