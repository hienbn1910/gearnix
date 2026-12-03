import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { z } from 'zod'
import { ApiError, apiFetch, type components } from '../api/client'
import { ErrorMessage } from '../components/ErrorMessage'
import { FormField } from '../components/FormField'
import { adminStockKey, isUuid, ledgerPath } from '../inventory/stockFilters'
import { useStockItem } from '../inventory/stockItem'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'
import { NotFoundPage } from './NotFoundPage'

type StockAdjustmentRequest = components['schemas']['StockAdjustmentRequest']
type StockAdjustmentResponse = components['schemas']['StockAdjustmentResponse']

// The same limits as the API (StockAdjustmentRequestValidator).
const maxQuantity = 10_000
const reasonMinLength = 3
const reasonMaxLength = 500

/** The change as a whole number, or `undefined` while the text is not one (e.g. "", "-", "1.5"). */
function parseDelta(text: string): number | undefined {
  return /^[+-]?\d{1,6}$/.test(text.trim()) ? Number(text.trim()) : undefined
}

const limit = maxQuantity.toLocaleString('vi-VN')

/** The form's own checks; the API checks the same rules again. Field names match the inputs' ids. */
const adjustmentSchema = z.object({
  quantityDelta: z
    .string()
    .transform(parseDelta)
    .refine((delta) => delta !== undefined && delta !== 0 && Math.abs(delta) <= maxQuantity, {
      message: `Nhập số nguyên khác 0, từ -${limit} đến +${limit}.`,
    })
    .transform((delta) => delta!),
  reason: z
    .string()
    .trim()
    .min(reasonMinLength, `Lý do dài từ ${reasonMinLength} đến ${reasonMaxLength} ký tự.`)
    .max(reasonMaxLength, `Lý do dài từ ${reasonMinLength} đến ${reasonMaxLength} ký tự.`),
})

/**
 * Correct one stock item's OnHand after a count (Admin only: separation of duties, Workflow.md §3). Opened from a
 * stock overview row; on success it goes to the stock item's ledger, where the new movement is on top.
 */
export function StockAdjustmentPage() {
  const [searchParams] = useSearchParams()
  const skuId = searchParams.get('skuId')
  const warehouseId = searchParams.get('warehouseId')
  if (!isUuid(skuId) || !isUuid(warehouseId)) {
    return <NotFoundPage />
  }
  return <AdjustmentForm key={`${skuId}-${warehouseId}`} skuId={skuId} warehouseId={warehouseId} />
}

function AdjustmentForm({ skuId, warehouseId }: { skuId: string; warehouseId: string }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const stockItem = useStockItem(skuId, warehouseId)
  const item = stockItem.data ?? undefined
  const [deltaText, setDeltaText] = useState('')
  const [reason, setReason] = useState('')
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  const save = useMutation({
    mutationFn: (request: StockAdjustmentRequest) =>
      apiFetch<StockAdjustmentResponse>('/api/admin/stock/adjustments', { method: 'POST', body: request }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: adminStockKey }),
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (save.isPending) return
    const result = adjustmentSchema.safeParse({ quantityDelta: deltaText, reason })
    setFormError(undefined)
    if (!result.success) {
      const fieldErrors = zodFieldErrors(result.error)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})

    save.mutate(
      { skuId, warehouseId, ...result.data },
      {
        onSuccess: () => void navigate(ledgerPath(skuId, warehouseId)),
        onError: async (error) => {
          if (error instanceof ApiError && error.code === 'adjustment_below_reserved') {
            // The numbers changed since the page loaded, or the change was too large: reload them and say why.
            const fresh = await stockItem.refetch()
            const reserved = fresh.data?.reserved
            setFormError(
              reserved === undefined
                ? errorMessage(error)
                : `${errorMessage(error)} Hiện đang giữ ${reserved}, nên tồn thực tế sau điều chỉnh phải từ ${reserved} trở lên.`,
            )
            return
          }
          if (error instanceof ApiError && error.code === 'validation_failed') {
            const apiErrors = apiFieldErrors(error)
            setErrors(apiErrors)
            focusFirstError(apiErrors)
          }
          if (error instanceof ApiError && error.code === 'stock_item_not_found') void stockItem.refetch()
          setFormError(errorMessage(error))
        },
      },
    )
  }

  const delta = parseDelta(deltaText)
  const onHandAfter = item !== undefined && delta !== undefined ? Number(item.onHand) + delta : undefined

  return (
    <div>
      <title>{`Gearnix Admin — Điều chỉnh tồn${item ? ` ${item.skuCode} @ ${item.warehouseCode}` : ''}`}</title>
      <nav aria-label="Vị trí" className="text-sm text-muted">
        <Link to="/stock" className="hover:text-primary-hover hover:underline">
          Tồn kho
        </Link>
        {' / Điều chỉnh'}
      </nav>
      <h1 className="mt-2 text-2xl font-bold">
        Điều chỉnh tồn{item ? `: ${item.skuCode} tại ${item.warehouseCode}` : ''}
      </h1>

      {stockItem.isPending && (
        <p role="status" className="mt-4 text-muted">
          Đang tải số tồn…
        </p>
      )}
      {stockItem.isError && <ErrorMessage error={stockItem.error} onRetry={() => void stockItem.refetch()} />}
      {stockItem.data === null && (
        <p className="mt-4 text-muted">
          Kho này chưa có hàng của SKU này, nên không điều chỉnh được. Hàng mới vào kho qua phiếu nhập.
        </p>
      )}

      {item && (
        <form onSubmit={submit} noValidate className="mt-4 max-w-xl space-y-4 rounded-md border border-border bg-white p-4">
          <p>{item.productName}</p>
          <dl className="grid grid-cols-3 gap-3 text-center" aria-live="polite">
            <div className="rounded-md bg-surface p-2">
              <dt className="text-sm text-muted">Tồn thực tế</dt>
              <dd className="text-xl font-semibold">{item.onHand}</dd>
            </div>
            <div className="rounded-md bg-surface p-2">
              <dt className="text-sm text-muted">Đã giữ</dt>
              <dd className="text-xl font-semibold">{item.reserved}</dd>
            </div>
            <div className="rounded-md bg-surface p-2">
              <dt className="text-sm text-muted">Khả dụng</dt>
              <dd className="text-xl font-semibold">{item.available}</dd>
            </div>
          </dl>

          <FormField
            id="quantityDelta"
            label="Số lượng thay đổi (âm để giảm, ví dụ -2)"
            // Text, not number: a number input empties "+5" and hides what was typed; parseDelta checks it.
            type="text"
            autoComplete="off"
            value={deltaText}
            onChange={(e) => setDeltaText(e.target.value)}
            error={errors.quantityDelta}
          />
          <p className="text-sm" aria-live="polite">
            Tồn thực tế sau điều chỉnh:{' '}
            <span className="font-semibold">{onHandAfter === undefined ? '—' : onHandAfter}</span>
          </p>

          <div>
            <label htmlFor="reason" className="block text-sm font-medium">
              Lý do
            </label>
            <textarea
              id="reason"
              name="reason"
              rows={3}
              maxLength={reasonMaxLength}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              aria-invalid={errors.reason ? true : undefined}
              aria-describedby={errors.reason ? 'reason-error' : undefined}
              className={`mt-1 w-full rounded-md border bg-white px-3 py-2 ${errors.reason ? 'border-danger' : 'border-border'}`}
            />
            {errors.reason && (
              <p id="reason-error" className="mt-1 text-sm text-danger">
                {errors.reason}
              </p>
            )}
          </div>

          {formError && (
            <p role="alert" className="text-danger">
              {formError}
            </p>
          )}
          <div className="flex gap-3">
            <button
              type="submit"
              disabled={save.isPending}
              className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:opacity-60"
            >
              {save.isPending ? 'Đang lưu…' : 'Lưu điều chỉnh'}
            </button>
            <Link
              to={ledgerPath(skuId, warehouseId)}
              className="rounded-md border border-border px-4 py-2 hover:border-primary"
            >
              Xem sổ kho
            </Link>
          </div>
        </form>
      )}
    </div>
  )
}
