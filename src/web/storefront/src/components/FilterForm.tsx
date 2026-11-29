import { type FormEvent, useState } from 'react'
import { z } from 'zod'
import { type FieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { type FilterValues, brandMaxLength, maxPriceLimit } from '../lib/productFilters'
import { FormField } from './FormField'

// Shoppers often type "12.000.000", so dots and spaces between digits are ignored.
const priceInput = z
  .string()
  .transform((value) => value.replace(/[.\s]/g, ''))
  .refine((value) => value === '' || (/^\d+$/.test(value) && Number(value) <= maxPriceLimit), {
    message: `Nhập số tiền từ 0 đến ${maxPriceLimit.toLocaleString('vi-VN')}.`,
  })
  .transform((value) => (value === '' ? undefined : Number(value)))

const filterSchema = z
  .object({
    brand: z
      .string()
      .trim()
      .max(brandMaxLength, `Tối đa ${brandMaxLength} ký tự.`)
      .transform((value) => (value === '' ? undefined : value)),
    minPrice: priceInput,
    maxPrice: priceInput,
  })
  .refine((values) => values.minPrice === undefined || values.maxPrice === undefined || values.minPrice <= values.maxPrice, {
    message: 'Giá đến phải lớn hơn hoặc bằng giá từ.',
    path: ['maxPrice'],
  })

type Props = {
  initial: FilterValues
  onApply: (values: FilterValues) => void
}

/** Brand and price filters, applied when the form is submitted rather than on every key press. */
export function FilterForm({ initial, onApply }: Props) {
  const [brand, setBrand] = useState(initial.brand ?? '')
  const [minPrice, setMinPrice] = useState(initial.minPrice?.toString() ?? '')
  const [maxPrice, setMaxPrice] = useState(initial.maxPrice?.toString() ?? '')
  const [errors, setErrors] = useState<FieldErrors>({})

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result = filterSchema.safeParse({ brand, minPrice, maxPrice })
    if (!result.success) {
      const errors = zodFieldErrors(result.error)
      setErrors(errors)
      focusFirstError(errors)
      return
    }
    setErrors({})
    onApply(result.data)
  }

  const hasFilters = initial.brand !== undefined || initial.minPrice !== undefined || initial.maxPrice !== undefined

  return (
    <form onSubmit={submit} noValidate aria-label="Bộ lọc" className="grid gap-3 sm:grid-cols-[1fr_1fr_1fr_auto] sm:items-start">
      <FormField id="brand" label="Thương hiệu" value={brand} onChange={(e) => setBrand(e.target.value)} error={errors.brand} />
      <FormField
        id="minPrice"
        label="Giá từ (₫)"
        inputMode="numeric"
        value={minPrice}
        onChange={(e) => setMinPrice(e.target.value)}
        error={errors.minPrice}
      />
      <FormField
        id="maxPrice"
        label="Giá đến (₫)"
        inputMode="numeric"
        value={maxPrice}
        onChange={(e) => setMaxPrice(e.target.value)}
        error={errors.maxPrice}
      />
      <div className="flex gap-2 sm:mt-6">
        <button type="submit" className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover">
          Lọc
        </button>
        {hasFilters && (
          <button
            type="button"
            onClick={() => onApply({})}
            className="rounded-md border border-border bg-white px-4 py-2 hover:border-primary hover:text-primary-hover"
          >
            Xóa bộ lọc
          </button>
        )}
      </div>
    </form>
  )
}
