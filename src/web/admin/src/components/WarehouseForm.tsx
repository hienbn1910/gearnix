import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'
import { z } from 'zod'
import { ApiError, apiFetch, type components } from '../api/client'
import { adminStockKey } from '../inventory/stockFilters'
import { type Warehouse, adminWarehousesKey } from '../inventory/warehouses'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'
import { FormField } from './FormField'

type CreateWarehouseRequest = components['schemas']['CreateWarehouseRequest']
type UpdateWarehouseRequest = components['schemas']['UpdateWarehouseRequest']

// The same limits as the API's warehouse validators (WarehouseTextRules, CreateWarehouseRequestValidator).
const textRules = {
  name: z.string().trim().min(1, 'Vui lòng nhập tên kho.').max(100, 'Tên kho tối đa 100 ký tự.'),
  city: z.string().trim().min(1, 'Vui lòng nhập thành phố.').max(100, 'Thành phố tối đa 100 ký tự.'),
}
const createSchema = z.object({
  code: z
    .string()
    .trim()
    .regex(/^[A-Za-z0-9]{2,10}$/, 'Mã kho gồm 2–10 chữ cái không dấu hoặc chữ số, ví dụ HN02.'),
  ...textRules,
})
const updateSchema = z.object(textRules)

type Props = {
  /** The warehouse being edited, or `undefined` to create one. */
  warehouse: Warehouse | undefined
  onDone: (message: string) => void
  onCancel: () => void
}

/**
 * Create or edit a warehouse. The code is chosen once and never changes (Glossary: Warehouse code), so editing shows
 * it read-only. Remount it (with a `key`) to switch between warehouses.
 */
export function WarehouseForm({ warehouse, onDone, onCancel }: Props) {
  const queryClient = useQueryClient()
  const [code, setCode] = useState(warehouse?.code ?? '')
  const [name, setName] = useState(warehouse?.name ?? '')
  const [city, setCity] = useState(warehouse?.city ?? '')
  const [isActive, setIsActive] = useState(warehouse?.isActive ?? true)
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  const save = useMutation({
    mutationFn: (request: CreateWarehouseRequest | UpdateWarehouseRequest) =>
      warehouse === undefined
        ? apiFetch<Warehouse>('/api/admin/warehouses', { method: 'POST', body: request })
        : apiFetch<Warehouse>(`/api/admin/warehouses/${warehouse.id}`, { method: 'PUT', body: request }),
    onSuccess: (saved) => {
      // The stock overview shows warehouse codes and active flags too.
      void queryClient.invalidateQueries({ queryKey: adminWarehousesKey })
      void queryClient.invalidateQueries({ queryKey: adminStockKey })
      onDone(warehouse === undefined ? `Đã thêm kho ${saved.code}.` : `Đã lưu kho ${saved.code}.`)
    },
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result =
      warehouse === undefined ? createSchema.safeParse({ code, name, city }) : updateSchema.safeParse({ name, city })
    if (!result.success) {
      const fieldErrors = zodFieldErrors(result.error)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})
    setFormError(undefined)
    save.mutate(
      { ...result.data, isActive },
      {
        onError: (error) => {
          if (error instanceof ApiError && error.code === 'warehouse_code_taken') {
            setErrors({ code: errorMessage(error) })
            focusFirstError({ code: '' })
          } else if (error instanceof ApiError && error.code === 'validation_failed') {
            const fieldErrors = apiFieldErrors(error)
            setErrors(fieldErrors)
            focusFirstError(fieldErrors)
            setFormError(errorMessage(error))
          } else {
            setFormError(errorMessage(error))
          }
        },
      },
    )
  }

  return (
    <form onSubmit={submit} noValidate className="space-y-3 rounded-md border border-border bg-white p-4">
      <h2 className="text-lg font-semibold">{warehouse === undefined ? 'Thêm kho' : `Sửa kho ${warehouse.code}`}</h2>
      {warehouse === undefined ? (
        <FormField
          id="code"
          label="Mã kho"
          value={code}
          onChange={(e) => setCode(e.target.value)}
          maxLength={10}
          autoComplete="off"
          error={errors.code}
        />
      ) : (
        <p>
          <span className="block text-sm font-medium">Mã kho</span>
          <span className="mt-1 block">{warehouse.code} (không thể đổi)</span>
        </p>
      )}
      <FormField id="name" label="Tên kho" value={name} onChange={(e) => setName(e.target.value)} maxLength={100} error={errors.name} />
      <FormField id="city" label="Thành phố" value={city} onChange={(e) => setCity(e.target.value)} maxLength={100} error={errors.city} />
      <label className="flex items-center gap-2">
        <input type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
        Đang hoạt động
      </label>
      <p className="text-sm text-muted">
        Kho ngừng hoạt động không nhận giữ hàng mới, nhưng vẫn nhập kho, điều chỉnh và xuất các đơn đã giữ được.
      </p>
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
          {save.isPending ? 'Đang lưu…' : 'Lưu'}
        </button>
        <button type="button" onClick={onCancel} className="rounded-md border border-border px-4 py-2 hover:border-primary">
          Hủy
        </button>
      </div>
    </form>
  )
}
