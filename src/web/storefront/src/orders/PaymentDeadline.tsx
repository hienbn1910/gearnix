import { useEffect, useEffectEvent, useState } from 'react'
import { formatDateTime } from '../lib/dates'
import type { ReceivedOrder } from './useOrders'

type Props = {
  received: ReceivedOrder
  /** Called once when the countdown reaches zero while the page is open. */
  onDeadline: () => void
}

/**
 * Counts down to the payment deadline. The time left is `expiresAt − serverNow`, both from the server, minus the time
 * that has passed since the answer arrived; the device's own clock is never used (Workflow.md §7.8). At zero the
 * order is only called overdue: whether it has expired is the server's decision.
 */
export function PaymentDeadline({ received: { order, receivedAt }, onDeadline }: Props) {
  const deadline = receivedAt + Date.parse(order.expiresAt) - Date.parse(order.serverNow)
  const [now, setNow] = useState(() => performance.now())
  const reachedDeadline = useEffectEvent(onDeadline)

  useEffect(() => {
    if (performance.now() >= deadline) return // already overdue when it arrived: nothing to wait for
    const timer = setInterval(() => {
      const current = performance.now()
      setNow(current)
      if (current < deadline) return
      clearInterval(timer)
      reachedDeadline()
    }, 1000)
    return () => clearInterval(timer)
  }, [deadline])

  const secondsLeft = Math.ceil((deadline - Math.max(now, receivedAt)) / 1000)

  return (
    <>
      {/* Screen readers can read the timer, but are not interrupted by it every second. */}
      {secondsLeft > 0 && (
        <p>
          Còn{' '}
          <span role="timer" className="font-semibold tabular-nums">
            {formatDuration(secondsLeft)}
          </span>{' '}
          để thanh toán (trước {formatDateTime(order.expiresAt)}).
        </p>
      )}
      <p role="status" className={secondsLeft > 0 ? 'sr-only' : 'text-danger'}>
        {secondsLeft > 0 ? '' : 'Đã quá hạn thanh toán. Đơn hàng sẽ sớm hết hiệu lực.'}
      </p>
    </>
  )
}

/** e.g. "14:05" (minutes and seconds). */
function formatDuration(seconds: number): string {
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`
}
