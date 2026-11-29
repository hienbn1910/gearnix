import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'
import { z } from 'zod'
import { ApiError, apiFetch, type components } from '../api/client'
import { useAdminCategories } from '../catalog/categories'
import { type Product, adminProductKey, adminProductsKey } from '../catalog/products'
import { type SpecRow, specsSchema, specsToRows } from '../catalog/specs'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'
import { CategorySelect } from './CategorySelect'
import { FormField } from './FormField'
import { SpecsEditor } from './SpecsEditor'

type ProductRequest = components['schemas']['ProductRequest']

// The same limits as the API's ProductRequestValidator.
const productSchema = z.object({
  categoryId: z.string().min(1, 'Vui lòng chọn danh mục.'),
  name: z.string().trim().min(1, 'Vui lòng nhập tên.').max(200, 'Tên tối đa 200 ký tự.'),
  brand: z.string().trim().min(1, 'Vui lòng nhập thương hiệu.').max(100, 'Thương hiệu tối đa 100 ký tự.'),
  description: z.string().trim().max(5000, 'Mô tả tối đa 5000 ký tự.'),
  isActive: z.boolean(),
  specs: specsSchema,
})

type Props = {
  /** The product being edited, or `undefined` to create one. */
  product: Product | undefined
  onSaved: (product: Product) => void
}

/** Create or edit a product's own fields and specs. SKUs are edited separately, on the product page. */
export function ProductForm({ product, onSaved }: Props) {
  const queryClient = useQueryClient()
  const categories = useAdminCategories()

  const [categoryId, setCategoryId] = useState(product?.categoryId ?? '')
  const [name, setName] = useState(product?.name ?? '')
  const [brand, setBrand] = useState(product?.brand ?? '')
  const [description, setDescription] = useState(product?.description ?? '')
  const [isActive, setIsActive] = useState(product?.isActive ?? true)
  // The generated type of specs is unusable (Record<string, never>); the API sends a flat JSON object.
  const [specRows, setSpecRows] = useState<SpecRow[]>(() => specsToRows((product?.specs ?? {}) as Record<string, unknown>))
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  const save = useMutation({
    mutationFn: (request: ProductRequest) =>
      product === undefined
        ? apiFetch<Product>('/api/admin/products', { method: 'POST', body: request })
        : apiFetch<Product>(`/api/admin/products/${product.id}`, { method: 'PUT', body: request }),
    onSuccess: (saved) => {
      queryClient.setQueryData(adminProductKey(saved.id), saved)
      void queryClient.invalidateQueries({ queryKey: adminProductsKey })
      onSaved(saved)
    },
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result = productSchema.safeParse({ categoryId, name, brand, description, isActive, specs: specRows })
    if (!result.success) {
      const fieldErrors = zodFieldErrors(result.error)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})
    setFormError(undefined)
    // The generated request type has the same unusable specs type, hence the cast.
    save.mutate({ ...result.data, specs: result.data.specs as ProductRequest['specs'] }, {
      onError: (error) => {
        if (error instanceof ApiError && error.code === 'category_not_found') {
          setErrors({ categoryId: errorMessage(error) })
          focusFirstError({ categoryId: '' })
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
      {formError && (
        <p role="alert" className="rounded-md border border-danger bg-danger-surface p-3 text-danger">
          {formError}
        </p>
      )}
      {categories.isError && (
        <p role="alert" className="text-danger">
          Không tải được danh mục: {errorMessage(categories.error)}
        </p>
      )}

      <div className="grid gap-4 sm:grid-cols-2">
        <FormField id="name" label="Tên" value={name} onChange={(e) => setName(e.target.value)} error={errors.name} />
        <FormField id="brand" label="Thương hiệu" value={brand} onChange={(e) => setBrand(e.target.value)} error={errors.brand} />
        <CategorySelect
          id="categoryId"
          label="Danh mục"
          categories={categories.data?.items ?? []}
          emptyLabel={categories.isPending ? 'Đang tải…' : 'Chọn danh mục'}
          value={categoryId}
          onChange={(e) => setCategoryId(e.target.value)}
          error={errors.categoryId}
        />
        <div className="flex items-center gap-2 sm:mt-6">
          <input
            id="isActive"
            type="checkbox"
            checked={isActive}
            onChange={(e) => setIsActive(e.target.checked)}
            className="h-4 w-4"
          />
          <label htmlFor="isActive">Đang bán (bỏ chọn để ẩn khỏi storefront)</label>
        </div>
      </div>

      <div>
        <label htmlFor="description" className="block text-sm font-medium">
          Mô tả
        </label>
        <textarea
          id="description"
          rows={4}
          value={description}
          onChange={(e) => setDescription(e.target.value)}
          aria-invalid={errors.description ? true : undefined}
          aria-describedby={errors.description ? 'description-error' : undefined}
          className={`mt-1 w-full rounded-md border bg-white px-3 py-2 ${errors.description ? 'border-danger' : 'border-border'}`}
        />
        {errors.description && (
          <p id="description-error" className="mt-1 text-sm text-danger">
            {errors.description}
          </p>
        )}
      </div>

      <SpecsEditor rows={specRows} onChange={setSpecRows} errors={errors} />

      <button
        type="submit"
        disabled={save.isPending}
        className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
      >
        {save.isPending ? 'Đang lưu…' : product === undefined ? 'Tạo sản phẩm' : 'Lưu sản phẩm'}
      </button>
    </form>
  )
}
