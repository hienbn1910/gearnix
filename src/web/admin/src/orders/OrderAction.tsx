import { useId, useState } from 'react'

type Props = {
  label: string
  question: string
  confirmLabel: string
  pendingLabel: string
  onConfirm: () => void
  isPending: boolean
}

/** Shipping and completing cannot be undone, so each takes a second click. */
export function OrderAction({ label, question, confirmLabel, pendingLabel, onConfirm, isPending }: Props) {
  const questionId = useId()
  const [isConfirming, setIsConfirming] = useState(false)
  const [wasDeclined, setWasDeclined] = useState(false)

  if (!isConfirming) {
    return (
      <button
        type="button"
        autoFocus={wasDeclined} // the button that had the focus is gone
        onClick={() => setIsConfirming(true)}
        className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover"
      >
        {label}
      </button>
    )
  }

  return (
    <div role="group" aria-labelledby={questionId} className="rounded-md border border-border bg-white p-4">
      <p id={questionId}>{question}</p>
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
          Quay lại
        </button>
        <button
          type="button"
          onClick={onConfirm}
          disabled={isPending}
          className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
        >
          {isPending ? pendingLabel : confirmLabel}
        </button>
      </div>
    </div>
  )
}
