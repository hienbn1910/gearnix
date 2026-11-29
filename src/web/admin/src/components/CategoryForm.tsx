import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'
import { z } from 'zod'
import { ApiError, apiFetch, type components } from '../api/client'
import { type Category, adminCategoriesKey } from '../catalog/categories'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'
import { FormField } from './FormField'

type CategoryRequest = components['schemas']['CategoryRequest']

// The same limits as the API's CategoryRequestValidator.
const categorySchema = z.object({
  name: z.string().trim().min(1, 'Vui lòng nhập tên.').max(100, 'Tên tối đa 100 ký tự.'),
  parentId: z.string().transform((value) => (value === '' ? null : value)),
  sortOrder: z
    .string()
    .trim()
    .regex(/^\d+$/, 'Nhập số nguyên từ 0 đến 1000.')
    .transform(Number)
    .refine((value) => value <= 1000, 'Nhập số nguyên từ 0 đến 1000.'),
})

type Props = {
  /** The category being edited, or `undefined` to create one. */
  category: Category | undefined
  /** Top-level categories, the only possible parents. */
  topLevel: Category[]
  /** Whether the edited category has sub-categories (then it must stay top-level). */
  hasChildren: boolean
  onDone: (message: string) => void
  onCancel: () => void
}

/** Create or edit a category. Remount it (with a `key`) to switch between categories. */
export function CategoryForm({ category, topLevel, hasChildren, onDone, onCancel }: Props) {
  const queryClient = useQueryClient()
  const [name, setName] = useState(category?.name ?? '')
  const [parentId, setParentId] = useState(category?.parentId ?? '')
  const [sortOrder, setSortOrder] = useState(String(category?.sortOrder ?? 0))
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  const save = useMutation({
    mutationFn: (request: CategoryRequest) =>
      category === undefined
        ? apiFetch<Category>('/api/admin/categories', { method: 'POST', body: request })
        : apiFetch<Category>(`/api/admin/categories/${category.id}`, { method: 'PUT', body: request }),
    onSuccess: (saved) => {
      void queryClient.invalidateQueries({ queryKey: adminCategoriesKey })
      onDone(category === undefined ? `Đã thêm danh mục "${saved.name}".` : `Đã lưu danh mục "${saved.name}".`)
    },
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result = categorySchema.safeParse({ name, parentId, sortOrder })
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
        if (error instanceof ApiError && error.code === 'invalid_category_parent') {
          setErrors({ parentId: errorMessage(error) })
          focusFirstError({ parentId: '' })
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

  const parents = topLevel.filter((candidate) => candidate.id !== category?.id)

  return (
    <form onSubmit={submit} noValidate className="space-y-4 rounded-md border border-border bg-white p-4">
      <h2 className="text-lg font-semibold">{category === undefined ? 'Thêm danh mục' : `Sửa: ${category.name}`}</h2>
      {formError && (
        <p role="alert" className="rounded-md border border-danger bg-danger-surface p-3 text-danger">
          {formError}
        </p>
      )}
      <FormField
        id="name"
        label="Tên"
        autoFocus={category !== undefined} // "Sửa" moves the keyboard user straight into the form
        value={name}
        onChange={(e) => setName(e.target.value)}
        error={errors.name}
      />

      <div>
        <label htmlFor="parentId" className="block text-sm font-medium">
          Danh mục cha
        </label>
        <select
          id="parentId"
          value={parentId}
          onChange={(e) => setParentId(e.target.value)}
          disabled={hasChildren}
          aria-invalid={errors.parentId ? true : undefined}
          aria-describedby={errors.parentId ? 'parentId-error' : hasChildren ? 'parentId-hint' : undefined}
          className={`mt-1 w-full rounded-md border bg-white px-3 py-2 disabled:text-muted ${errors.parentId ? 'border-danger' : 'border-border'}`}
        >
          <option value="">Không có (danh mục cấp 1)</option>
          {parents.map((parent) => (
            <option key={parent.id} value={parent.id}>
              {parent.name}
            </option>
          ))}
        </select>
        {hasChildren && (
          <p id="parentId-hint" className="mt-1 text-sm text-muted">
            Danh mục này có danh mục con nên phải là danh mục cấp 1.
          </p>
        )}
        {errors.parentId && (
          <p id="parentId-error" className="mt-1 text-sm text-danger">
            {errors.parentId}
          </p>
        )}
      </div>

      <FormField
        id="sortOrder"
        label="Thứ tự (số nhỏ đứng trước)"
        inputMode="numeric"
        value={sortOrder}
        onChange={(e) => setSortOrder(e.target.value)}
        error={errors.sortOrder}
      />

      <div className="flex flex-wrap gap-2">
        <button
          type="submit"
          disabled={save.isPending}
          className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
        >
          {save.isPending ? 'Đang lưu…' : category === undefined ? 'Thêm' : 'Lưu'}
        </button>
        {category !== undefined && (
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
