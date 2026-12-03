import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { z } from 'zod'
import { ApiError, apiFetch, type components } from '../api/client'
import { FormField } from '../components/FormField'
import { SkuPicker } from '../components/SkuPicker'
import { WarehouseSelect } from '../components/WarehouseSelect'
import { type PickedSku, skuLabel } from '../inventory/skus'
import { adminStockKey, ledgerPath } from '../inventory/stockFilters'
import { useAllWarehouses } from '../inventory/warehouses'
import { type FieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'

type GoodsReceiptRequest = components['schemas']['GoodsReceiptRequest']
type GoodsReceiptResponse = components['schemas']['GoodsReceiptResponse']

// The same limits as the API (GoodsReceiptRequestValidator).
const maxLines = 100
const maxQuantity = 10_000

/** A form line. `key` stays the same while lines are added and removed, so inputs and errors keep their line. */
type Line = { key: number; sku: PickedSku | undefined; quantity: string }

const skuFieldId = (line: Line) => `line-${line.key}-sku`
const quantityFieldId = (line: Line) => `line-${line.key}-quantity`

/** A saved receipt, with the SKU labels the form knew (the response only has SKU ids). */
type Saved = { receipt: GoodsReceiptResponse; labels: Map<string, string> }

const quantityMessage = `Số lượng là số nguyên từ 1 đến ${maxQuantity.toLocaleString('vi-VN')}.`

/** The form's own checks; the API checks the same rules again (client-side validation is UX, not security). */
const receiptSchema = z.object({
  warehouseId: z.string().min(1, 'Vui lòng chọn kho nhận hàng.'),
  lines: z
    .array(
      z.object({
        sku: z.custom<PickedSku>((sku) => sku !== undefined, 'Vui lòng chọn SKU.'),
        quantity: z
          .string()
          .trim()
          .refine((text) => /^\d{1,5}$/.test(text) && Number(text) >= 1 && Number(text) <= maxQuantity, {
            message: quantityMessage,
          })
          .transform(Number),
      }),
    )
    .min(1)
    .max(maxLines),
})

/** Zod names a line's field "lines.<index>.<field>"; the form's inputs are named by the line's stable key. */
function receiptFieldErrors(error: z.ZodError, lines: Line[]): FieldErrors {
  const errors: FieldErrors = {}
  for (const [field, message] of Object.entries(zodFieldErrors(error))) {
    const match = /^lines\.(\d+)\.(sku|quantity)$/.exec(field)
    const line = match ? lines[Number(match[1])] : undefined
    if (line === undefined) errors[field] = message
    else errors[match?.[2] === 'sku' ? skuFieldId(line) : quantityFieldId(line)] = message
  }
  return errors
}

/**
 * A 400 from the API names fields like "warehouseId" or "lines[1].quantity". Each is shown on its input: the line
 * index is the position in the request, which is the position in the form.
 */
function apiErrorsOnFields(error: ApiError, lines: Line[]): FieldErrors {
  const errors: FieldErrors = {}
  for (const field of Object.keys(error.errors)) {
    const match = /^lines\[(\d+)\]\.(skuId|quantity)$/.exec(field)
    const line = match ? lines[Number(match[1])] : undefined
    if (field === 'warehouseId') errors.warehouseId = 'Kho này chưa hợp lệ.'
    else if (line && match?.[2] === 'skuId') errors[skuFieldId(line)] = 'SKU này chưa hợp lệ.'
    else if (line) errors[quantityFieldId(line)] = 'Số lượng này chưa hợp lệ.'
  }
  return errors
}

/**
 * Record a goods receipt (Warehouse staff and Admins): goods delivered to one warehouse, one line per SKU
 * (GLOSSARY: Goods receipt, Receipt line). Every line raises OnHand and writes a stock movement.
 */
export function GoodsReceiptPage() {
  const [saved, setSaved] = useState<Saved>()
  // A new key gives a fresh, empty form after "Nhập phiếu mới".
  const [formKey, setFormKey] = useState(0)

  return (
    <div>
      <title>Gearnix Admin — Nhập kho</title>
      <h1 className="text-2xl font-bold">Nhập kho</h1>
      {saved === undefined ? (
        <ReceiptForm key={formKey} onSaved={setSaved} />
      ) : (
        <ReceiptSummary
          saved={saved}
          onNew={() => {
            setSaved(undefined)
            setFormKey((key) => key + 1)
          }}
        />
      )}
    </div>
  )
}

function ReceiptForm({ onSaved }: { onSaved: (saved: Saved) => void }) {
  const queryClient = useQueryClient()
  const warehouses = useAllWarehouses()
  const nextKey = useRef(1)
  const [warehouseId, setWarehouseId] = useState('')
  const [lines, setLines] = useState<Line[]>([{ key: 0, sku: undefined, quantity: '' }])
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  const save = useMutation({
    mutationFn: (request: GoodsReceiptRequest) =>
      apiFetch<GoodsReceiptResponse>('/api/admin/stock/receipts', { method: 'POST', body: request }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: adminStockKey }),
  })

  const updateLine = (key: number, changes: Partial<Line>) =>
    setLines((current) => current.map((line) => (line.key === key ? { ...line, ...changes } : line)))

  const addLine = () => {
    const key = nextKey.current++
    setLines((current) => [...current, { key, sku: undefined, quantity: '' }])
    // Focus the new line's SKU search once it is on the page.
    window.setTimeout(() => document.getElementById(`line-${key}-sku`)?.focus())
  }

  const removeLine = (key: number) => {
    setLines((current) => current.filter((line) => line.key !== key))
    // The button just pressed disappears; keep focus inside the form.
    window.setTimeout(() => document.getElementById('add-line')?.focus())
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    // A receipt is not idempotent (W2-03): never send it twice.
    if (save.isPending) return
    const result = receiptSchema.safeParse({ warehouseId, lines })
    setFormError(undefined)
    if (!result.success) {
      const fieldErrors = receiptFieldErrors(result.error, lines)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})

    // The request's line order is the form's, so an API error on "lines[i]" names `sent[i]`.
    const sent = lines
    const parsed = result.data
    save.mutate(
      {
        warehouseId: parsed.warehouseId,
        lines: parsed.lines.map((line) => ({ skuId: line.sku.skuId, quantity: line.quantity })),
      },
      {
        onSuccess: (receipt) =>
          onSaved({ receipt, labels: new Map(parsed.lines.map((line) => [line.sku.skuId, line.sku.label])) }),
        onError: (error) => {
          if (error instanceof ApiError && error.code === 'warehouse_not_found') {
            setErrors({ warehouseId: errorMessage(error) })
            focusFirstError({ warehouseId: '' })
            return
          }
          if (error instanceof ApiError && error.code === 'validation_failed') {
            const apiErrors = apiErrorsOnFields(error, sent)
            setErrors(apiErrors)
            focusFirstError(apiErrors)
          }
          setFormError(errorMessage(error))
        },
      },
    )
  }

  const chosenSkuIds = lines.flatMap((line) => (line.sku ? [line.sku.skuId] : []))

  return (
    <form onSubmit={submit} noValidate className="mt-4 space-y-4 rounded-md border border-border bg-white p-4">
      <WarehouseSelect
        id="warehouseId"
        label="Kho nhận hàng"
        warehouses={warehouses.data?.items ?? []}
        emptyLabel={warehouses.isPending ? 'Đang tải danh sách kho…' : 'Chọn kho'}
        value={warehouseId}
        onChange={(e) => setWarehouseId(e.target.value)}
        error={errors.warehouseId}
        className="max-w-md"
      />
      {warehouses.isError && (
        <p role="alert" className="text-danger">
          Chưa tải được danh sách kho: {errorMessage(warehouses.error)}
        </p>
      )}

      <fieldset>
        <legend className="text-lg font-semibold">Các dòng hàng ({lines.length})</legend>
        <p className="text-sm text-muted">
          Mỗi SKU chỉ có một dòng; tối đa {maxLines} dòng. SKU đã ngừng bán vẫn nhập được.
        </p>
        <ol className="mt-2 space-y-3">
          {lines.map((line, index) => (
            <li
              key={line.key}
              className="grid gap-3 rounded-md border border-border p-3 sm:grid-cols-[2fr_1fr_auto] sm:items-start"
            >
              <SkuPicker
                id={skuFieldId(line)}
                label={`SKU dòng ${index + 1}`}
                value={line.sku}
                onChange={(sku) =>
                  updateLine(line.key, { sku: sku ? { skuId: sku.skuId, label: skuLabel(sku) } : undefined })
                }
                excludedSkuIds={chosenSkuIds}
                error={errors[skuFieldId(line)]}
              />
              <FormField
                id={quantityFieldId(line)}
                label={`Số lượng dòng ${index + 1}`}
                type="number"
                inputMode="numeric"
                min={1}
                max={maxQuantity}
                step={1}
                value={line.quantity}
                onChange={(e) => updateLine(line.key, { quantity: e.target.value })}
                error={errors[quantityFieldId(line)]}
              />
              <button
                type="button"
                onClick={() => removeLine(line.key)}
                disabled={lines.length === 1 || save.isPending}
                aria-label={`Xóa dòng ${index + 1}`}
                className="rounded-md border border-border px-3 py-2 hover:border-danger hover:text-danger disabled:text-muted disabled:hover:border-border sm:mt-6"
              >
                Xóa
              </button>
            </li>
          ))}
        </ol>
        <button
          id="add-line"
          type="button"
          onClick={addLine}
          disabled={lines.length >= maxLines}
          className="mt-3 rounded-md border border-border px-4 py-2 hover:border-primary disabled:text-muted"
        >
          Thêm dòng
        </button>
      </fieldset>

      {formError && (
        <p role="alert" className="text-danger">
          {formError}
        </p>
      )}
      <button
        type="submit"
        disabled={save.isPending}
        className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:opacity-60"
      >
        {save.isPending ? 'Đang lưu…' : 'Lưu phiếu nhập'}
      </button>
    </form>
  )
}

function ReceiptSummary({ saved, onNew }: { saved: Saved; onNew: () => void }) {
  const { receipt, labels } = saved
  const warehouses = useAllWarehouses()
  const warehouse = warehouses.data?.items.find((w) => w.id === receipt.warehouseId)
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => heading.current?.focus(), [])

  return (
    <section aria-labelledby="receipt-saved" className="mt-4 rounded-md border border-border bg-white p-4">
      {/* Focus moves here, so screen readers announce the result and keyboard users start from it. */}
      <h2
        id="receipt-saved"
        ref={heading}
        tabIndex={-1}
        className="text-lg font-semibold"
      >
        Đã lưu phiếu nhập{warehouse ? ` vào kho ${warehouse.code}` : ''}.
      </h2>
      <div className="mt-3 overflow-x-auto">
        <table className="w-full border-collapse text-left">
          <thead>
            <tr className="border-b border-border">
              <th scope="col" className="p-2">SKU</th>
              <th scope="col" className="p-2 text-right">Số lượng nhập</th>
              <th scope="col" className="p-2 text-right">Tồn thực tế sau</th>
              <th scope="col" className="p-2">
                <span className="sr-only">Thao tác</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {receipt.lines.map((line) => (
              <tr key={line.skuId} className="border-b border-border">
                <td className="p-2">{labels.get(line.skuId) ?? line.skuId}</td>
                <td className="p-2 text-right">+{line.quantity}</td>
                <td className="p-2 text-right font-semibold">{line.onHandAfter}</td>
                <td className="p-2 text-right">
                  <Link
                    to={ledgerPath(line.skuId, receipt.warehouseId)}
                    className="text-primary underline hover:text-primary-hover"
                    aria-label={`Sổ kho của ${labels.get(line.skuId) ?? 'SKU này'}`}
                  >
                    Sổ kho
                  </Link>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <button
        type="button"
        onClick={onNew}
        className="mt-4 rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover"
      >
        Nhập phiếu mới
      </button>
    </section>
  )
}
