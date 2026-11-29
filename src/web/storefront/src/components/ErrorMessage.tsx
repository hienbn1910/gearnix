import { errorMessage } from '../lib/messages'

type Props = {
  error: unknown
  onRetry: () => void
}

/** The error state of a page: a Vietnamese message and a retry button. */
export function ErrorMessage({ error, onRetry }: Props) {
  return (
    <div role="alert" className="rounded-md border border-danger bg-danger-surface p-4 text-danger">
      <p>{errorMessage(error)}</p>
      <button
        type="button"
        onClick={onRetry}
        className="mt-3 rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover"
      >
        Thử lại
      </button>
    </div>
  )
}
