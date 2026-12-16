import { useRef } from 'react'
import { useNavigate } from 'react-router'
import type { ApiError } from '../api/client'
import { errorMessage } from '../lib/messages'
import { useStartPayment } from './usePayments'

type Props = {
  orderId: string
  label: string
  disabled?: boolean
  /** Replaces the current page in the browser history, so "back" does not return to a finished payment. */
  replace?: boolean
  /** Called when the order can no longer be paid. This button may disappear then, and its own message with it. */
  onRefused?: (error: ApiError) => void
}

/** Starts a payment and opens its payment page. Every press is a new payment, so the button is disabled meanwhile. */
export function StartPayment({ orderId, label, disabled = false, replace = false, onRefused }: Props) {
  const navigate = useNavigate()
  const startPayment = useStartPayment(orderId, onRefused)
  // The second click of a double click can arrive before the button is shown as disabled.
  const isSent = useRef(false)
  const isBusy = startPayment.isPending || startPayment.isSuccess // after success the next page is opening

  const start = () => {
    if (isSent.current) return
    isSent.current = true
    startPayment.mutate(undefined, {
      // These callbacks do not run when the customer has left the page in the meantime.
      onSuccess: ({ paymentUrl }) => void navigate(paymentUrl, { replace }),
      onError: () => {
        isSent.current = false
      },
    })
  }

  return (
    <div>
      <button
        type="button"
        disabled={disabled || isBusy}
        onClick={start}
        className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
      >
        {isBusy ? 'Đang mở trang thanh toán…' : label}
      </button>
      <p role="alert" className="text-danger">
        {startPayment.isError && errorMessage(startPayment.error)}
      </p>
    </div>
  )
}
