import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'
import { z } from 'zod'
import { ApiError, apiFetch, type components } from '../api/client'
import { type AttributeRow, attributesSchema, attributesToRows } from '../catalog/attributes'
import { type Sku, adminProductKey, adminProductsKey } from '../catalog/products'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'
import { AttributesEditor } from './AttributesEditor'
import { FormField } from './FormField'

type SkuRequest = components['schemas']['SkuRequest']

// The same limits as the API's SkuRequestValidator.
const skuSchema = z.object({
  skuCode: z
    .string()
    .trim()
    .transform((value) => value.toUpperCase())
    .pipe(
      z
        .string()
        .min(3, 'Mã SKU cần 3–50 ký tự.')
        .max(50, 'Mã SKU cần 3–50 ký tự.')
        .regex(/^[A-Z0-9]+(-[A-Z0-9]+)*$/, 'Chỉ dùng chữ, số và dấu gạch ngang giữa chúng, ví dụ NVX-128-BLK.'),
    ),
  variantName: z.string().trim().min(1, 'Vui lòng nhập tên phiên bản.').max(100, 'Tối đa 100 ký tự.'),
  // Whole VND; "12.990.000" is accepted as typed.
  price: z
    .string()
    .transform((value) => value.replace(/[.\s]/g, ''))
    .refine((value) => /^\d{1,10}$/.test(value) && Number(value) >= 1 && Number(value) <= 1_000_000_000, {
      message: 'Nhập giá là số nguyên từ 1 đến 1.000.000.000 ₫.',
    })
    .transform(Number),
  attributes: attributesSchema,
  isActive: z.boolean(),
})

type Props = {
  productId: string
  /** The SKU being edited, or `undefined` to add one. */
  sku: Sku | undefined
  onDone: (message: string) => void
  onCancel: () => void
}

/** Add or edit a SKU. The product, including its min price, is read again afterwards. */
export function SkuForm({ productId, sku, onDone, onCancel }: Props) {
  const queryClient = useQueryClient()
  const [skuCode, setSkuCode] = useState(sku?.skuCode ?? '')
  const [variantName, setVariantName] = useState(sku?.variantName ?? '')
  const [price, setPrice] = useState(sku === undefined ? '' : String(Number(sku.price)))
  const [attributeRows, setAttributeRows] = useState<AttributeRow[]>(() => attributesToRows(sku?.attributes ?? {}))
  const [isActive, setIsActive] = useState(sku?.isActive ?? true)
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  const save = useMutation({
    mutationFn: (request: SkuRequest) =>
      sku === undefined
        ? apiFetch<Sku>(`/api/admin/products/${productId}/skus`, { method: 'POST', body: request })
        : apiFetch<Sku>(`/api/admin/products/${productId}/skus/${sku.id}`, { method: 'PUT', body: request }),
    onSuccess: async (saved) => {
      // The server recomputes the min price; read the product again instead of guessing it here.
      await queryClient.invalidateQueries({ queryKey: adminProductKey(productId) })
      void queryClient.invalidateQueries({ queryKey: adminProductsKey })
      onDone(sku === undefined ? `Đã thêm SKU ${saved.skuCode}.` : `Đã lưu SKU ${saved.skuCode}.`)
    },
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result = skuSchema.safeParse({ skuCode, variantName, price, attributes: attributeRows, isActive })
    if (!result.success) {
      const fieldErrors = zodFieldErrors(result.error)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})
    setFormError(undefined)
    save.mutate(result.data, {
      onError: (error) => {
        if (error instanceof ApiError && error.code === 'sku_code_taken') {
          setErrors({ skuCode: errorMessage(error) })
          focusFirstError({ skuCode: '' })
        } else if (error instanceof ApiError && error.code === 'validation_failed') {
          const fieldErrors = apiFieldErrors(error)
          setErrors(fieldErrors)
          focusFirstError(fieldErrors)
          setFormError(errorMessage(error))
        } else {
          setFormError(errorMessage(error))
        }
      },
    })
  }

  return (
    <form onSubmit={submit} noValidate className="space-y-4 rounded-md border border-border bg-white p-4">
      <h3 className="font-semibold">{sku === undefined ? 'Thêm SKU' : `Sửa SKU ${sku.skuCode}`}</h3>
      {formError && (
        <p role="alert" className="rounded-md border border-danger bg-danger-surface p-3 text-danger">
          {formError}
        </p>
      )}
      <div className="grid gap-4 sm:grid-cols-3">
        <FormField
          id="skuCode"
          label="Mã SKU"
          autoFocus={sku !== undefined}
          autoCapitalize="characters"
          value={skuCode}
          onChange={(e) => setSkuCode(e.target.value)}
          error={errors.skuCode}
        />
        <FormField
          id="variantName"
          label="Tên phiên bản"
          value={variantName}
          onChange={(e) => setVariantName(e.target.value)}
          error={errors.variantName}
        />
        <FormField
          id="price"
          label="Giá (₫)"
          inputMode="numeric"
          value={price}
          onChange={(e) => setPrice(e.target.value)}
          error={errors.price}
        />
      </div>
      <AttributesEditor rows={attributeRows} onChange={setAttributeRows} errors={errors} />
      <div className="flex items-center gap-2">
        <input id="skuIsActive" type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} className="h-4 w-4" />
        <label htmlFor="skuIsActive">Đang bán</label>
      </div>
      <div className="flex flex-wrap gap-2">
        <button
          type="submit"
          disabled={save.isPending}
          className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
        >
          {save.isPending ? 'Đang lưu…' : sku === undefined ? 'Thêm SKU' : 'Lưu SKU'}
        </button>
        {sku !== undefined && (
          <button
            type="button"
            onClick={onCancel}
            className="rounded-md border border-border bg-white px-4 py-2 hover:border-primary hover:text-primary-hover"
          >
            Hủy
          </button>
        )}
      </div>
    </form>
  )
}
