import { type FormEvent, useState } from 'react'
import { z } from 'zod'
import { FormField } from '../components/FormField'
import { type FieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import type { SimulatePaymentRequest } from './usePayments'

// The API's limits (Workflow.md §9).
const delayMessage = 'Nhập số giây từ 0 đến 300.'
const delaySchema = z.object({
  delaySeconds: z
    .string()
    .trim()
    .regex(/^\d{1,3}$/, delayMessage)
    .transform(Number)
    .refine((seconds) => seconds <= 300, delayMessage),
})

// The generated type asks for every field, also those with a default.
const plain = { duplicate: false, delaySeconds: 0 }

type Props = {
  onChoose: (request: SimulatePaymentRequest) => void
  isPending: boolean
}

const secondaryButton =
  'rounded-md border border-border bg-white px-4 py-2 hover:border-primary hover:text-primary-hover disabled:text-muted'

/** What the mock gateway should do with the payment (Workflow.md §12.1). */
export function OutcomeChoice({ onChoose, isPending }: Props) {
  const [delaySeconds, setDelaySeconds] = useState('10')
  const [errors, setErrors] = useState<FieldErrors>({})

  const chooseDelayed = (event: FormEvent) => {
    event.preventDefault()
    const result = delaySchema.safeParse({ delaySeconds })
    const fieldErrors = result.success ? {} : zodFieldErrors(result.error)
    setErrors(fieldErrors)
    if (result.success) onChoose({ ...plain, outcome: 'Succeeded', delaySeconds: result.data.delaySeconds })
    else focusFirstError(fieldErrors)
  }

  return (
    <section aria-labelledby="outcome-heading" className="space-y-4">
      <h2 id="outcome-heading" className="text-lg font-semibold">
        Chọn kết quả thanh toán
      </h2>
      <div className="flex flex-wrap gap-3">
        <button
          type="button"
          disabled={isPending}
          onClick={() => onChoose({ ...plain, outcome: 'Succeeded' })}
          className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
        >
          Thành công
        </button>
        <button
          type="button"
          disabled={isPending}
          onClick={() => onChoose({ ...plain, outcome: 'Failed' })}
          className={secondaryButton}
        >
          Thất bại
        </button>
        <button
          type="button"
          disabled={isPending}
          onClick={() => onChoose({ ...plain, outcome: 'Succeeded', duplicate: true })}
          className={secondaryButton}
        >
          Webhook trùng
        </button>
      </div>
      <form onSubmit={chooseDelayed} noValidate className="flex flex-wrap items-end gap-3">
        <FormField
          id="delaySeconds"
          label="Gửi trễ (giây)"
          inputMode="numeric"
          autoComplete="off"
          value={delaySeconds}
          onChange={(event) => setDelaySeconds(event.target.value)}
          error={errors.delaySeconds}
        />
        <button type="submit" disabled={isPending} className={secondaryButton}>
          Thành công, gửi trễ
        </button>
      </form>
    </section>
  )
}
