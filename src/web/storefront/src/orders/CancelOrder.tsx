import { useState } from 'react'

type Props = {
  onCancel: () => void
  isPending: boolean
}

/** Cancelling cannot be undone, so it takes a second click. */
export function CancelOrder({ onCancel, isPending }: Props) {
  const [isConfirming, setIsConfirming] = useState(false)
  const [wasDeclined, setWasDeclined] = useState(false)

  if (!isConfirming) {
    return (
      <button
        type="button"
        autoFocus={wasDeclined} // the button that had the focus is gone
        onClick={() => setIsConfirming(true)}
        className="rounded-md border border-border bg-white px-4 py-2 hover:border-danger hover:text-danger"
      >
        Hủy đơn hàng
      </button>
    )
  }

  return (
    <div role="group" aria-labelledby="cancel-question" className="rounded-md border border-border bg-white p-4">
      <p id="cancel-question">Bạn có chắc muốn hủy đơn hàng này? Đơn đã hủy không khôi phục được.</p>
      <div className="mt-3 flex flex-wrap gap-3">
        {/* The first button was replaced, so the focus moves to the safe answer. */}
        <button
          type="button"
          autoFocus
          onClick={() => {
            setWasDeclined(true)
            setIsConfirming(false)
          }}
          disabled={isPending}
          className="rounded-md border border-border px-4 py-2 hover:border-primary hover:text-primary-hover disabled:text-muted"
        >
          Không hủy
        </button>
        <button
          type="button"
          onClick={onCancel}
          disabled={isPending}
          className="rounded-md bg-danger px-4 py-2 font-medium text-white disabled:bg-muted"
        >
          {isPending ? 'Đang hủy…' : 'Xác nhận hủy'}
        </button>
      </div>
    </div>
  )
}
