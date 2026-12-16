import { useEffect, useRef, useState } from 'react'
import { Link, Navigate, useParams, useSearchParams } from 'react-router'
import { ApiError } from '../api/client'
import { ErrorMessage } from '../components/ErrorMessage'
import { errorMessage } from '../lib/messages'
import { formatVnd } from '../lib/money'
import { PaymentDeadline } from '../orders/PaymentDeadline'
import { type ReceivedOrder, canStartPayment, useOrder } from '../orders/useOrders'
import { OutcomeChoice } from '../payments/OutcomeChoice'
import { StartPayment } from '../payments/StartPayment'
import { type SimulatePaymentRequest, useSimulatePayment } from '../payments/usePayments'
import { NotFoundPage } from './NotFoundPage'

// How the page learns the result (Workflow.md §7.9).
const pollEveryMs = 2_000
const waitAtMostMs = 60_000

/**
 * Where the customer is with this payment. The page only knows what was pressed here; whether the order is paid comes
 * from the order itself.
 */
type Step =
  | 'choosing'
  | 'waiting'
  | 'noAnswer' // nothing happened within the time limit
  | 'failed' // "failure" was pressed: the order stays unpaid, so polling it would show nothing
  | 'alreadySettled' // the outcome was chosen earlier, e.g. before the page was reloaded
  | 'unknownPayment' // the gateway does not know the payment, e.g. after a restart

/** The mock gateway's payment page (Glossary: Mock gateway). It exists for demonstrations; no money is involved. */
export function MockPaymentPage() {
  const { paymentId = '' } = useParams()
  const [searchParams] = useSearchParams()
  const orderId = searchParams.get('orderId') ?? ''
  if (orderId === '') return <PaymentNotFound />
  // The key starts afresh for every payment, so a new attempt does not inherit the state of the last one.
  return <Payment key={paymentId} paymentId={paymentId} orderId={orderId} />
}

function Payment({ paymentId, orderId }: { paymentId: string; orderId: string }) {
  const [step, setStep] = useState<Step>('choosing')
  const order = useOrder(orderId, step === 'waiting' ? pollEveryMs : undefined)

  // The page stops waiting after a while; leaving the page stops it too.
  useEffect(() => {
    if (step !== 'waiting') return
    const timer = setTimeout(() => setStep('noAnswer'), waitAtMostMs)
    return () => clearTimeout(timer)
  }, [step])

  if (order.data === undefined) {
    if (order.isPending) {
      return (
        <p role="status" className="text-muted">
          Đang tải thông tin thanh toán…
        </p>
      )
    }
    if (order.error instanceof ApiError && order.error.status === 404) return <PaymentNotFound />
    return <ErrorMessage error={order.error} onRetry={() => void order.refetch()} />
  }

  const { status } = order.data.order
  if (status === 'Paid' || status === 'Shipped' || status === 'Completed') {
    return <Navigate to={`/orders/${orderId}`} replace />
  }

  return (
    <PaymentDetails
      received={order.data}
      paymentId={paymentId}
      step={step}
      setStep={setStep}
      reload={() => void order.refetch()}
    />
  )
}

type DetailsProps = {
  received: ReceivedOrder
  paymentId: string
  step: Step
  setStep: (step: Step) => void
  reload: () => void
}

function PaymentDetails({ received, paymentId, step, setStep, reload }: DetailsProps) {
  const { order } = received
  const simulate = useSimulatePayment(paymentId)
  const headingRef = useRef<HTMLHeadingElement>(null)
  // The second click of a double click can arrive before the buttons are shown as disabled; its 409 would hide the
  // answer to the first.
  const isSent = useRef(false)
  const isUnpaid = order.status === 'PendingPayment'

  const goTo = (next: Step) => {
    setStep(next)
    headingRef.current?.focus() // the pressed button disappears with the step
  }

  const choose = (request: SimulatePaymentRequest) => {
    if (isSent.current) return
    isSent.current = true
    simulate.mutate(request, {
      onSuccess: () => goTo(request.outcome === 'Failed' ? 'failed' : 'waiting'),
      onError: (error) => {
        isSent.current = false
        const status = error instanceof ApiError ? error.status : undefined
        if (status === 409) goTo('alreadySettled')
        else if (status === 404) goTo('unknownPayment')
        else goTo('choosing') // the buttons are back; the error is shown above them
      },
    })
  }

  const checkAgain = () => {
    goTo('waiting')
    reload()
  }

  return (
    <div className="space-y-4">
      <title>{`Gearnix — Thanh toán đơn hàng ${order.orderNumber}`}</title>
      <h1 ref={headingRef} tabIndex={-1} className="text-2xl font-bold">
        Thanh toán đơn hàng {order.orderNumber}
      </h1>
      <p className="rounded-md bg-neutral-surface p-3 text-sm text-muted">
        Đây là trang thanh toán giả lập để trình diễn. Không có khoản tiền nào được thu.
      </p>
      <p className="text-lg">
        Số tiền: <span className="font-bold text-primary">{formatVnd(order.total)}</span>
      </p>

      {isUnpaid && <PaymentDeadline received={received} onDeadline={reload} />}

      <p role="status" className={isUnpaid && step === 'failed' ? 'text-danger' : ''}>
        {isUnpaid ? stepMessage(step, simulate.isSuccess ? simulate.variables : undefined) : endedMessage[order.status]}
      </p>

      {isUnpaid && step === 'choosing' && (
        <>
          {simulate.isError && (
            <p role="alert" className="text-danger">
              {errorMessage(simulate.error)}
            </p>
          )}
          <OutcomeChoice onChoose={choose} isPending={simulate.isPending} />
        </>
      )}

      {isUnpaid && (
        <div className="flex flex-wrap items-start gap-3">
          {(step === 'noAnswer' || step === 'alreadySettled') && (
            <button
              type="button"
              onClick={checkAgain}
              className="rounded-md border border-border bg-white px-4 py-2 hover:border-primary hover:text-primary-hover"
            >
              Kiểm tra lại
            </button>
          )}
          {/* Not after "noAnswer": the result may still be on its way, and a second payment could charge twice. */}
          {(step === 'failed' || step === 'alreadySettled' || step === 'unknownPayment') && canStartPayment(order) && (
            <StartPayment
              orderId={order.id}
              label="Thanh toán lại"
              replace
              onRefused={() => headingRef.current?.focus()}
            />
          )}
        </div>
      )}

      <Link to={`/orders/${order.id}`} className="inline-block text-primary underline hover:text-primary-hover">
        Về đơn hàng
      </Link>
    </div>
  )
}

const endedMessage: Partial<Record<ReceivedOrder['order']['status'], string>> = {
  Cancelled: 'Đơn hàng đã bị hủy nên không thể thanh toán.',
  Expired: 'Đơn hàng đã hết hạn thanh toán.',
}

/** `accepted` is the request the gateway accepted on this page, if any. */
function stepMessage(step: Step, accepted: SimulatePaymentRequest | undefined): string {
  switch (step) {
    case 'choosing':
      return ''
    case 'waiting': {
      const delay = Number(accepted?.delaySeconds ?? 0) // the generated type allows text
      return delay > 0
        ? `Đang chờ xác nhận thanh toán. Kết quả được gửi trễ ${delay} giây…`
        : 'Đang chờ xác nhận thanh toán…'
    }
    case 'noAnswer':
      return 'Chưa nhận được xác nhận thanh toán. Kết quả có thể đến muộn, bạn hãy kiểm tra lại sau ít phút.'
    case 'failed':
      return 'Thanh toán thất bại. Đơn hàng vẫn được giữ đến hết hạn thanh toán.'
    case 'alreadySettled':
      return 'Lần thanh toán này đã có kết quả trước đó. Hãy kiểm tra lại trước khi thanh toán lần nữa.'
    case 'unknownPayment':
      return 'Phiên thanh toán này không còn hiệu lực.'
  }
}

function PaymentNotFound() {
  return <NotFoundPage title="Không tìm thấy thanh toán" text="Thanh toán này không tồn tại hoặc không phải của bạn." />
}
